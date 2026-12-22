namespace CandidateSearch.Api.Domain;

/// <summary>
/// Controlled vocabularies for the fields that are picked from a list, not
/// typed freely. Values are stored in the canonical casing below — normalised
/// ON WRITE — so search can keep matching them exactly (plain b-tree index,
/// single IN) while still accepting any casing from the client.
/// <para>
/// The NormaliseVocabularyAndLowerLocationIndex migration carries its own frozen
/// copy of these lists; changing them here does not rewrite old data.
/// </para>
/// </summary>
public static class CandidateVocabulary
{
    public static readonly IReadOnlyList<string> Educations =
    [
        "High School", "Diploma",
        "B.A", "B.Com", "B.Sc", "BBA", "BCA", "B.E", "B.Tech",
        "M.A", "M.Com", "M.Sc", "MCA", "M.E", "M.Tech", "MBA",
        "PhD"
    ];

    public static readonly IReadOnlyList<string> Genders =
        ["Female", "Male", "Non-binary", "Other", "Prefer not to say"];

    private static readonly Dictionary<string, string> EducationLookup =
        Educations.ToDictionary(e => e, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> GenderLookup =
        Genders.ToDictionary(g => g, StringComparer.OrdinalIgnoreCase);

    /// <summary>Canonical casing, or null if blank or not in the vocabulary.</summary>
    public static string? CanonicalEducation(string? value) => Lookup(EducationLookup, value);

    /// <summary>Canonical casing, or null if blank or not in the vocabulary.</summary>
    public static string? CanonicalGender(string? value) => Lookup(GenderLookup, value);

    private static string? Lookup(Dictionary<string, string> map, string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : map.GetValueOrDefault(value.Trim());
}
