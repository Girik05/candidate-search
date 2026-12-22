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

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MinAge > MaxAge)
            yield return new ValidationResult("minAge cannot be greater than maxAge.",
                                              [nameof(MinAge), nameof(MaxAge)]);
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
