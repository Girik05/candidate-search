using CandidateSearch.Api.Domain;

namespace CandidateSearch.Api.Features.Candidates;

public enum CandidateSortField { CreatedAt, LastLoginAt, Age }

/// <summary>
/// Whitelisted sorting. The sortBy / sortOrder strings are only ever matched
/// against fixed literals and turned into a typed OrderBy — they are never
/// interpolated into SQL or into a dynamic LINQ string.
/// </summary>
public static class CandidateSort
{
    public static readonly string[] AllowedFields = ["createdAt", "lastLoginAt", "age"];

    /// <summary>The whitelist. Missing → default (createdAt); unknown → null (a 400).</summary>
    public static CandidateSortField? ParseField(string? sortBy) =>
        sortBy?.Trim().ToLowerInvariant() switch
        {
            null or ""    => CandidateSortField.CreatedAt,
            "createdat"   => CandidateSortField.CreatedAt,
            "lastloginat" => CandidateSortField.LastLoginAt,
            "age"         => CandidateSortField.Age,
            _             => null
        };

    /// <summary>Missing → default (desc); unknown → null (a 400).</summary>
    public static bool? ParseDescending(string? sortOrder) =>
        sortOrder?.Trim().ToLowerInvariant() switch
        {
            null or "" => true,
            "desc"     => true,
            "asc"      => false,
            _          => null
        };

    /// <summary>
    /// Typed ORDER BY for each allowed field, always followed by ThenBy(Id): when
    /// sort values tie (same created_at, same birthday), the id fixes the order,
    /// so OFFSET pagination can never repeat or skip a row between pages.
    /// <para>
    /// age is inverted onto date_of_birth: ascending AGE (youngest first) is
    /// date_of_birth DESC, descending age (oldest first) is date_of_birth ASC.
    /// </para>
    /// <para>
    /// Nullable sort keys (last_login_at, date_of_birth) put NULLs LAST in both
    /// directions. PostgreSQL's default puts NULLs FIRST for DESC, which would
    /// make "most recently active" open with everyone who never logged in. The
    /// cost: the leading "IS NULL" key stops a plain (tenant_id, col) index
    /// from supplying the order; an expression index can (see README).
    /// created_at is NOT NULL, so the default sort has no such key.
    /// </para>
    /// </summary>
    public static IOrderedQueryable<Candidate> OrderForSearch(
        this IQueryable<Candidate> q, CandidateSortField field, bool descending) =>
        (field, descending) switch
        {
            (CandidateSortField.CreatedAt, false) =>
                q.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id),
            (CandidateSortField.CreatedAt, true) =>
                q.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id),

            (CandidateSortField.LastLoginAt, false) =>
                q.OrderBy(c => c.LastLoginAt == null).ThenBy(c => c.LastLoginAt).ThenBy(c => c.Id),
            (CandidateSortField.LastLoginAt, true) =>
                q.OrderBy(c => c.LastLoginAt == null).ThenByDescending(c => c.LastLoginAt).ThenBy(c => c.Id),

            // ascending age = youngest first = latest date of birth first
            (CandidateSortField.Age, false) =>
                q.OrderBy(c => c.DateOfBirth == null).ThenByDescending(c => c.DateOfBirth).ThenBy(c => c.Id),
            // descending age = oldest first = earliest date of birth first
            (CandidateSortField.Age, true) =>
                q.OrderBy(c => c.DateOfBirth == null).ThenBy(c => c.DateOfBirth).ThenBy(c => c.Id),

            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Not a whitelisted sort field.")
        };
}
