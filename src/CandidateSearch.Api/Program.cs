using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CandidateSearch.Api.Common;
using CandidateSearch.Api.Data;
using CandidateSearch.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// ---------- configuration ----------
// Nothing secret is hardcoded. Connection string and signing key come from
// appsettings / environment variables / user-secrets.
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>()
          ?? throw new InvalidOperationException("Jwt configuration section is missing.");

if (string.IsNullOrWhiteSpace(jwt.SigningKey) || jwt.SigningKey.Length < 32)
    throw new InvalidOperationException("Jwt:SigningKey must be at least 32 characters.");

builder.Services.AddSingleton(jwt);

// ---------- database ----------
// SQL parameter VALUES in the logs (emails, bcrypt hashes) are OFF by default.
// Explicit opt-in only, and only honoured in Development, e.g.:
//   Database__EnableSensitiveDataLogging=true dotnet run
// SQL text itself is still logged at Information either way.
var logSqlParameterValues =
    builder.Environment.IsDevelopment() &&
    builder.Configuration.GetValue<bool>("Database:EnableSensitiveDataLogging");

builder.Services.AddDbContext<AppDbContext>(o =>
{
    o.UseNpgsql(builder.Configuration.GetConnectionString("Postgres"));
    if (logSqlParameterValues)
        o.EnableSensitiveDataLogging();
});

// ---------- services ----------
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
// The request's tenant, for AppDbContext's global query filter. Scoped, like
// the context: one per request, so a tenant can never carry over between requests.
builder.Services.AddScoped<ITenantContext, TenantContext>();

// Benchmark instrumentation (Server-Timing header). Off unless
// Diagnostics:ServerTiming=true; see benchmark/RESULTS.md.
var serverTiming = new ServerTimingOptions
{
    Enabled = builder.Configuration.GetValue<bool>("Diagnostics:ServerTiming")
};
builder.Services.AddSingleton(serverTiming);
builder.Services.AddScoped<ServerTimingRecorder>();

// ---------- auth ----------
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer           = true,
            ValidIssuer              = jwt.Issuer,
            ValidateAudience         = true,
            ValidAudience            = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey         = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidateLifetime         = true,
            // Default is 5 minutes, which would let an expired token keep working.
            ClockSkew                = TimeSpan.Zero
        };

        // The default 401 has an empty body. The brief asks for a real 401
        // rather than a silently empty result, so write a ProblemDetails and
        // say in the header when the reason was expiry.
        options.Events = new JwtBearerEvents
        {
            // A correctly signed token with no usable tenant_id claim is not a
            // valid caller: every query is tenant-scoped, so reject it here (401)
            // rather than let it through to queries that would match nothing.
            OnTokenValidated = ctx =>
            {
                if (TenantContext.Parse(ctx.Principal?.FindFirstValue(TenantContext.ClaimType)) is null)
                    ctx.Fail("The token has no valid tenant_id claim.");
                return Task.CompletedTask;
            },
            OnAuthenticationFailed = ctx =>
            {
                if (ctx.Exception is SecurityTokenExpiredException)
                    ctx.Response.Headers.Append("x-token-expired", "true");
                return Task.CompletedTask;
            },
            OnChallenge = async ctx =>
            {
                ctx.HandleResponse();                 // stop the default empty 401
                ctx.Response.StatusCode  = StatusCodes.Status401Unauthorized;
                // Content type goes to WriteAsJsonAsync itself; the plain overload
                // would overwrite a pre-set ContentType with application/json.
                await ctx.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title  = "Unauthorized",
                    Detail = ctx.Response.Headers.ContainsKey("x-token-expired")
                        ? "The access token has expired."
                        : "A valid bearer token is required."
                }.WithTraceId(ctx.HttpContext), (JsonSerializerOptions?)null, "application/problem+json");
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    // Lets you paste a token into Swagger and call the protected endpoints.
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste the JWT only - Swagger adds the 'Bearer ' prefix."
    });
    // Microsoft.OpenApi 2.x (Swashbuckle 10): references are their own type and
    // must be bound to the document, so the requirement is built from a callback.
    o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", doc)] = []
    });
});

builder.Services.AddCors(o => o.AddPolicy("frontend", p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()
    // Browsers hide non-safelisted response headers from cross-origin JS unless
    // exposed. The frontend reads this one to say "session expired" rather than
    // "please log in".
    .WithExposedHeaders("x-token-expired")));

var app = builder.Build();

// First in the pipeline so it can catch anything thrown further down.
app.UseMiddleware<ExceptionHandlingMiddleware>();
if (serverTiming.Enabled) app.UseMiddleware<ServerTimingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("frontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

// Lets the integration tests (tests/CandidateSearch.Api.Tests) host the app
// with WebApplicationFactory<Program>.
public partial class Program;
