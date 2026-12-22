using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CandidateSearch.Api.Common;

public static class ProblemDetailsExtensions
{
    /// <summary>
    /// Adds the same <c>traceId</c> ASP.NET Core puts on its own validation 400s,
    /// computed the same way the framework does (Activity id, falling back to
    /// HttpContext.TraceIdentifier), so every error body has one shape and its
    /// traceId can be matched to the server log line for that request.
    /// </summary>
    public static ProblemDetails WithTraceId(this ProblemDetails problem, HttpContext ctx)
    {
        problem.Extensions["traceId"] = Activity.Current?.Id ?? ctx.TraceIdentifier;
        return problem;
    }
}
