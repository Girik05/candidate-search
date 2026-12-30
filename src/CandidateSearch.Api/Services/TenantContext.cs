using System.Globalization;
using System.Security.Claims;

namespace CandidateSearch.Api.Services;

/// <summary>
/// The tenant every database query in this request is scoped to. AppDbContext
/// reads it in its global query filter, so no query can forget it.
///
/// Where the tenant comes from, and ONLY from:
///   - an authenticated request: the signed JWT's tenant_id claim;
///   - register / login (anonymous, before any token exists): the tenant slug
///     in the payload, resolved against the tenants table and set with Use().
/// Never a header, query string, route value or body field on any other
/// request: those are attacker-controlled. Nothing in this class can read them.
///
/// No tenant at all means queries match nothing (see AppDbContext.NoTenant):
/// the filter fails closed, not open.
/// </summary>
public interface ITenantContext
{
    int? TenantId { get; }

    /// <summary>
    /// For register/login only: scope this request to the tenant the payload
    /// named. Refuses to contradict an authenticated caller's claim.
    /// </summary>
    void Use(int tenantId);
}

public sealed class TenantContext : ITenantContext
{
    public const string ClaimType = "tenant_id";

    private readonly IHttpContextAccessor _http;
    private int? _assigned;

    public TenantContext(IHttpContextAccessor http) => _http = http;

    public int? TenantId => _assigned ?? FromClaim();

    public void Use(int tenantId)
    {
        var claimed = FromClaim();
        if (claimed is not null && claimed != tenantId)
            throw new InvalidOperationException(
                $"Refusing to switch an authenticated request from tenant {claimed} to {tenantId}.");
        _assigned = tenantId;
    }

    private int? FromClaim()
    {
        var user = _http.HttpContext?.User;
        return user?.Identity?.IsAuthenticated == true ? Parse(user.FindFirstValue(ClaimType)) : null;
    }

    /// <summary>A positive integer, or null. Also used to reject tokens at authentication.</summary>
    public static int? Parse(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
}
