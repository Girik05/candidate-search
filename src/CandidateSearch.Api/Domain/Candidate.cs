namespace CandidateSearch.Api.Domain;

/// <summary>
/// A candidate is both the authenticated user and the searchable profile.
/// One table keeps Task 3's "exclude me from my own results" a single
/// WHERE clause instead of a join.
/// </summary>
public class Candidate
{
    public int Id { get; set; }

    // The owning tenant (FK to tenants.id). Present since the first migration,
    // because it is cheap at the start and a nightmare to retrofit once there
    // is data. Set at registration from the resolved tenant slug.
    public int TenantId { get; set; }

    // --- credentials: the only fields registration requires ---
    public string Email { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;

    // --- profile: optional at registration, filled in later ---
    // The brief's own /register example posts email + password only, so these
    // cannot be mandatory. Search filters are "applied only when supplied",
    // so a null here simply never matches that filter.
    public string? Name { get; set; }

    // Date of birth, NOT age. A stored age is wrong the day after you write it.
    // minAge/maxAge in Task 4 becomes a range over this column, which indexes.
    public DateOnly? DateOfBirth { get; set; }

    public string? Gender { get; set; }
    public string? Location { get; set; }
    public string? Education { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
}
