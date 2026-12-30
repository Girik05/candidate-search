namespace CandidateSearch.Api.Domain;

/// <summary>
/// An organisation whose candidates are isolated from every other tenant's.
/// Candidates reference it through candidates.tenant_id (foreign key).
///
/// The slug is the public, human-typed identifier ("alpha"): registration and
/// login name the tenant by slug, and it is resolved against this table to the
/// numeric id that goes into the JWT. After login the tenant is never taken
/// from request input again — only from the signed tenant_id claim.
/// </summary>
public class Tenant
{
    /// <summary>Assigned explicitly (not an identity): tenants are provisioned, not self-registered.</summary>
    public int Id { get; set; }

    /// <summary>Lowercase, unique, e.g. "alpha".</summary>
    public string Slug { get; set; } = null!;

    public string Name { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
}
