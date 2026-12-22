using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace CandidateSearch.Api.Common;

/// <summary>
/// The brief is explicit: a bad token must never produce a 500 or a silently
/// empty result. This turns an InvalidTokenException into a clean 401
/// and anything else into a 500 ProblemDetails instead of an HTML error page.
/// </summary>
public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _log;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> log)
    {
        _next = next;
        _log = log;
    }

    public async Task Invoke(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (InvalidTokenException ex)
        {
            _log.LogWarning(ex, "Rejected request with an invalid token.");
            await Write(ctx, StatusCodes.Status401Unauthorized, "Unauthorized",
                        "The supplied token is missing or invalid.");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Unhandled exception.");
            await Write(ctx, StatusCodes.Status500InternalServerError, "Unexpected error",
                        "An unexpected error occurred.");
        }
    }

    private static async Task Write(HttpContext ctx, int status, string title, string detail)
    {
        if (ctx.Response.HasStarted) return;      // too late to change the status
        ctx.Response.Clear();
        ctx.Response.StatusCode = status;
        // Content type passed to WriteAsJsonAsync itself: setting
        // Response.ContentType first does nothing, because the plain overload
        // overwrites it with application/json.
        await ctx.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = ctx.Request.Path
        }.WithTraceId(ctx), (JsonSerializerOptions?)null, "application/problem+json");
    }
}
