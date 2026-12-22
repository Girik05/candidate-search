namespace CandidateSearch.Api.Features.Candidates;

/// <summary>
/// The controlled vocabularies the search filters accept, in canonical casing
/// and display order. The frontend renders its education checkboxes and gender
/// dropdown from this, so the lists exist in exactly one place
/// (Domain/CandidateVocabulary.cs).
/// </summary>
public record FilterOptionsResponse(
    IReadOnlyList<string> Educations,
    IReadOnlyList<string> Genders);
