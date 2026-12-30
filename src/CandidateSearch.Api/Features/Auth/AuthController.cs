using CandidateSearch.Api.Common;
using CandidateSearch.Api.Data;
using CandidateSearch.Api.Domain;
using CandidateSearch.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CandidateSearch.Api.Features.Auth;

[ApiController]
[Route("api/auth")]
[AllowAnonymous]            // these two are the only unprotected endpoints
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IJwtTokenService _jwt;
    private readonly ITenantContext _tenant;

    public AuthController(AppDbContext db, IJwtTokenService jwt, ITenantContext tenant)
    {
        _db = db;
        _jwt = jwt;
        _tenant = tenant;
    }

    /// <summary>
    /// The tenant named by slug in the register/login payload, or null. These
    /// two anonymous endpoints are the only places a tenant comes from request
    /// input: someone has to say which organisation they are joining or
    /// logging in to. Everything after login reads the signed tenant_id claim.
    /// </summary>
    private Task<int?> ResolveTenantIdAsync(string slug, CancellationToken ct)
    {
        var normalised = slug.Trim().ToLowerInvariant();
        return _db.Tenants
            .Where(t => t.Slug == normalised)
            .Select(t => (int?)t.Id)
            .FirstOrDefaultAsync(ct);
    }

    [HttpPost("register")]
    [ProducesResponseType(typeof(RegisterResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest req, CancellationToken ct)
    {
        // [ApiController] has already returned 400 + ValidationProblemDetails
        // if the DataAnnotations on RegisterRequest failed, so by this line the
        // shape of the input is known good.

        // An unknown tenant is a validation error. Registration has to say so;
        // it does reveal which slugs exist, which are not secret (they are
        // typed on the login screen).
        if (await ResolveTenantIdAsync(req.Tenant, ct) is not { } tenantId)
        {
            ModelState.AddModelError(nameof(RegisterRequest.Tenant), "Unknown tenant.");
            return ValidationProblem(ModelState);
        }

        // From here on this request is scoped to that tenant: the global query
        // filter adds tenant_id to the lookup below, and SaveChanges refuses
        // to write the candidate into any other tenant.
        _tenant.Use(tenantId);

        var email = req.Email.Trim().ToLowerInvariant();

        var taken = await _db.Candidates.AnyAsync(c => c.Email == email, ct);

        if (taken)
            return EmailTaken();

        var candidate = new Candidate
        {
            TenantId     = tenantId,
            Email        = email,
            // Work factor 12. Higher is safer but slower; 12 is ~250ms on
            // commodity hardware, which is the usual sweet spot.
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password, workFactor: 12),
            Name         = req.Name?.Trim(),
            DateOfBirth  = req.DateOfBirth,
            // Controlled vocabularies are stored in canonical casing (validated
            // above by [InVocabulary]), so search can match them exactly.
            Gender       = CandidateVocabulary.CanonicalGender(req.Gender),
            Location     = req.Location?.Trim(),
            Education    = CandidateVocabulary.CanonicalEducation(req.Education),
            CreatedAt    = DateTime.UtcNow
        };

        _db.Candidates.Add(candidate);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ux_candidates_tenant_email"
        })
        {
            // The AnyAsync check above can lose a race against a simultaneous
            // registration. The unique index is the real guarantee; this turns
            // THAT violation — and only that one — back into the documented 409.
            // Anything else (outage, other constraint) is not caught here and
            // becomes a 500: reporting a broken database as "email already
            // registered" would be the worst possible failure mode.
            return EmailTaken();
        }

        // No Location header: the only GET for a candidate is /api/candidates/me,
        // which needs a token this caller does not have yet. Pointing Location
        // at the POST itself (CreatedAtAction(nameof(Register))) was wrong.
        // null, not string.Empty: an empty string still emits "Location: ".
        return Created((string?)null, new RegisterResponse(candidate.Id, candidate.Email));
    }

    private ObjectResult EmailTaken() => Conflict(new ProblemDetails
    {
        Status = StatusCodes.Status409Conflict,
        Title = "Email already registered",
        Detail = "An account with this email already exists."
    }.WithTraceId(HttpContext));

    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();

        // An unknown tenant behaves exactly like an unknown email: no lookup
        // hit, the dummy-hash verify below, the same 401 body.
        Candidate? candidate = null;
        if (await ResolveTenantIdAsync(req.Tenant, ct) is { } tenantId)
        {
            _tenant.Use(tenantId);      // the global query filter scopes the lookup
            candidate = await _db.Candidates.FirstOrDefaultAsync(c => c.Email == email, ct);
        }

        // Verify even when the email (or tenant) is unknown, against a throwaway
        // hash. Returning early would make a wrong email measurably faster than
        // a wrong password, which leaks which accounts exist (timing attack).
        var hash = candidate?.PasswordHash ?? DummyHash;
        var passwordOk = BCrypt.Net.BCrypt.Verify(req.Password, hash);

        if (candidate is null || !passwordOk)
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Invalid credentials",
                // Deliberately does not say which part was wrong.
                Detail = "Organisation, email or password is incorrect."
            }.WithTraceId(HttpContext));

        candidate.LastLoginAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        var result = _jwt.Create(candidate);
        return Ok(new AuthResponse(result.Token, result.ExpiresIn));
    }

    // A real BCrypt hash of a value nobody can log in with, so the verify call
    // above costs the same as a genuine one.
    private const string DummyHash =
        "$2a$12$C6UzMDM.H6dfI/f/IKcEe.3YkBIpYYCeJ/bJRkYIjhRFi0Ym9kKCu";
}
