using System.ComponentModel.DataAnnotations;

namespace CandidateSearch.Api.Features.Candidates;

/// <summary>
/// Query-string parameters for GET /api/candidates/search. Every filter is
/// optional and is applied only when supplied. Invalid input is rejected by
/// [ApiController] as a 400 ValidationProblemDetails before the action runs.
/// </summary>
public class CandidateSearchQuery : IValidatableObject
{
    // ---------- Task 4: age, gender, location ----------
    // Bounded so the age -> date-of-birth translation (DateOnly.AddYears) can
    // never be pushed out of range into an exception and a 500.
    [Range(0, 150)] public int? MinAge { get; set; }
    [Range(0, 150)] public int? MaxAge { get; set; }

    [MaxLength(32)]  public string? Gender { get; set; }
    [MaxLength(128)] public string? Location { get; set; }

    // ---------- Task 5: education multi-select ----------
    /// <summary>Comma-separated, e.g. <c>B.Tech,MBA</c>. See <see cref="EducationValues"/>.</summary>
    [MaxLength(1000)] public string? Education { get; set; }

    /// <summary>
    /// Parsed education list: split on commas, each entry trimmed, empty entries
    /// dropped, duplicates removed. A parameter that is present but parses to
    /// zero values (<c>education=</c>, <c>education=,,</c>) means NO education
    /// filter — not "match nothing". That keeps "parameter supplied but empty"
    /// identical to "parameter omitted", which is what a cleared multi-select in
    /// a UI sends.
    /// </summary>
    public List<string> EducationValues() =>
        (Education ?? "")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct()
            .ToList();

    // ---------- Tasks 6-7: date ranges (yyyy-MM-dd, UTC days, both ends inclusive) ----------
    public DateOnly? CreatedFrom { get; set; }
    public DateOnly? CreatedTo { get; set; }
    public DateOnly? LastLoginFrom { get; set; }
    public DateOnly? LastLoginTo { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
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

/// <summary>One search result. Shape fixed by the brief.</summary>
public record CandidateSearchItem(
    int Id,
    string? Name,
    int? Age,
    string? Education,
    string? Location,
    DateTime CreatedAt,
    DateTime? LastLoginAt);
