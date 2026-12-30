using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CandidateSearch.Api.Common;

namespace CandidateSearch.Api.Services;

/// <summary>
/// The logged-in candidate, read from the JWT claims. Task 3 uses CandidateId
/// to exclude the caller from their own search results. The tenant is not
/// here: ITenantContext is its single source, read by the global query filter.
/// </summary>
public interface ICurrentUser
{
    int CandidateId { get; }
    string Email { get; }
}

public class CurrentUser : ICurrentUser
{
    private readonly ClaimsPrincipal _principal;

    public CurrentUser(IHttpContextAccessor accessor)
    {
        _principal = accessor.HttpContext?.User
            ?? throw new InvalidOperationException("No HttpContext.");
    }

    public int CandidateId => int.Parse(Require(ClaimTypes.NameIdentifier, JwtRegisteredClaimNames.Sub));
    public string Email    => Require(ClaimTypes.Email, JwtRegisteredClaimNames.Email);

    // ASP.NET Core remaps some short JWT claim names to long URI ones, so look
    // for both spellings rather than assuming which survived.
    private string Require(params string[] types)
    {
        foreach (var t in types)
        {
            var v = _principal.FindFirstValue(t);
            if (!string.IsNullOrWhiteSpace(v)) return v;
        }

        // Reaching here means [Authorize] passed but the token lacks a claim we
        // depend on — a bad token, not a server fault. 401, never 500.
        throw new InvalidTokenException($"Token is missing claim: {string.Join(" / ", types)}");
    }
}
