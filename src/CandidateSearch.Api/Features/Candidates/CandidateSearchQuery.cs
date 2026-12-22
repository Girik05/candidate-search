using System.ComponentModel.DataAnnotations;
using CandidateSearch.Api.Common;
using CandidateSearch.Api.Domain;

namespace CandidateSearch.Api.Features.Candidates;

/// <summary>
/// The search FILTERS, shared by the OFFSET search (CandidateSearchQuery) and
/// the keyset search (KeysetSearchQuery), so both validate and filter
/// identically. Every filter is optional and is applied only when supplied.
/// Invalid input is rejected by [ApiController] as a 400
/// ValidationProblemDetails before the action runs.
/// </summary>
public abstract class CandidateFilterQuery : IValidatableObject
{
    // ---------- Task 4: age, gender, location ----------
    // Bounded so the age -> date-of-birth translation (DateOnly.AddYears) can
    // never be pushed out of range into an exception and a 500.
    [Range(0, 150)] public int? MinAge { get; set; }
    [Range(0, 150)] public int? MaxAge { get; set; }

    /// <summary>Controlled vocabulary, any casing (<c>female</c> matches <c>Female</c>).</summary>
    [MaxLength(32), InVocabulary(Vocabulary.Gender)] public string? Gender { get; set; }

    /// <summary>Free text, matched case-insensitively.</summary>
    [MaxLength(128)] public string? Location { get; set; }

    // ---------- Task 5: education multi-select ----------
    /// <summary>Comma-separated, any casing, e.g. <c>b.tech,MBA</c>. See <see cref="EducationValues"/>.</summary>
    [MaxLength(1000)] public string? Education { get; set; }

    /// <summary>The raw entries: split on commas, trimmed, empty entries dropped.</summary>
    private IEnumerable<string> EducationEntries() =>
        (Education ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Parsed education list in CANONICAL casing, duplicates removed (so
    /// <c>b.tech,B.Tech</c> is one value). Stored values are canonical too, so
    /// the SQL can stay an exact-match IN. A parameter that is present but
    /// parses to zero values (<c>education=</c>, <c>education=,,</c>) means NO
    /// education filter — not "match nothing". That keeps "parameter supplied
    /// but empty" identical to "parameter omitted", which is what a cleared
    /// multi-select in a UI sends. Unknown values never reach here: Validate
    /// rejects them with a 400.
    /// </summary>
    public List<string> EducationValues() =>
        EducationEntries()
            .Select(CandidateVocabulary.CanonicalEducation)
            .OfType<string>()
            .Distinct()
            .ToList();

    // ---------- Tasks 6-7: date ranges (yyyy-MM-dd, UTC days, both ends inclusive) ----------
    public DateOnly? CreatedFrom { get; set; }
    public DateOnly? CreatedTo { get; set; }
    public DateOnly? LastLoginFrom { get; set; }
    public DateOnly? LastLoginTo { get; set; }

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var unknown = EducationEntries().Where(e => CandidateVocabulary.CanonicalEducation(e) is null).ToList();
        if (unknown.Count > 0)
            yield return new ValidationResult(
                $"Unrecognised education value(s): {string.Join(", ", unknown)}. " +
                $"Allowed (any casing): {string.Join(", ", CandidateVocabulary.Educations)}.",
                [nameof(Education)]);

        if (MinAge > MaxAge)
            yield return new ValidationResult("minAge cannot be greater than maxAge.",
                                              [nameof(MinAge), nameof(MaxAge)]);
        if (CreatedFrom > CreatedTo)
            yield return new ValidationResult("createdFrom cannot be after createdTo.",
                                              [nameof(CreatedFrom), nameof(CreatedTo)]);
        if (LastLoginFrom > LastLoginTo)
            yield return new ValidationResult("lastLoginFrom cannot be after lastLoginTo.",
                                              [nameof(LastLoginFrom), nameof(LastLoginTo)]);
    }
}

/// <summary>
/// Query-string parameters for GET /api/candidates/search: the filters plus
/// OFFSET pagination and whitelisted sorting (Tasks 9-10).
/// </summary>
public class CandidateSearchQuery : CandidateFilterQuery
{
    /// <summary>1-based. Out-of-range values are rejected, never clamped.</summary>
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;

    /// <summary>1..100. Above 100 is a 400, not silently clamped.</summary>
    [Range(1, 100)] public int PageSize { get; set; } = 20;

    /// <summary>createdAt | lastLoginAt | age (case-insensitive). Default createdAt.</summary>
    public string? SortBy { get; set; }

    /// <summary>asc | desc (case-insensitive). Default desc.</summary>
    public string? SortOrder { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Same whitelist the query uses, so "valid" and "sortable" cannot drift.
        if (CandidateSort.ParseField(SortBy) is null)
            yield return new ValidationResult(
                $"sortBy must be one of: {string.Join(", ", CandidateSort.AllowedFields)}.", [nameof(SortBy)]);
        if (CandidateSort.ParseDescending(SortOrder) is null)
            yield return new ValidationResult("sortOrder must be 'asc' or 'desc'.", [nameof(SortOrder)]);

        // OFFSET is (page - 1) * pageSize; a huge page would overflow int into a 500.
        if ((long)(Page - 1) * PageSize > int.MaxValue)
            yield return new ValidationResult("page is too large for this pageSize.", [nameof(Page)]);

        foreach (var r in base.Validate(validationContext)) yield return r;
    }
}

/// <summary>Search response. Shape fixed by the brief.</summary>
public record CandidateSearchResponse(
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<CandidateSearchItem> Items);

/// <summary>One search result. Shape fixed by the brief.</summary>
public record CandidateSearchItem(
    int Id,
    string? Name,
    int? Age,
    string? Education,
    string? Location,
    DateTime CreatedAt,
    DateTime? LastLoginAt);
