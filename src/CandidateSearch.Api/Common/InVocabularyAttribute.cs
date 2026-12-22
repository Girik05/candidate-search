using System.ComponentModel.DataAnnotations;
using CandidateSearch.Api.Domain;

namespace CandidateSearch.Api.Common;

public enum Vocabulary { Education, Gender }

/// <summary>
/// The value, if supplied, must be in the controlled vocabulary (any casing).
/// Blank counts as "not supplied" — the fields are optional.
/// </summary>
public class InVocabularyAttribute(Vocabulary vocabulary) : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext ctx)
    {
        if (value is not string s || string.IsNullOrWhiteSpace(s))
            return ValidationResult.Success;

        var (canonical, allowed) = vocabulary switch
        {
            Vocabulary.Education => (CandidateVocabulary.CanonicalEducation(s), CandidateVocabulary.Educations),
            Vocabulary.Gender    => (CandidateVocabulary.CanonicalGender(s),    CandidateVocabulary.Genders),
            _ => throw new ArgumentOutOfRangeException(nameof(vocabulary))
        };

        return canonical is not null
            ? ValidationResult.Success
            : new ValidationResult(
                $"'{s.Trim()}' is not a recognised {vocabulary.ToString().ToLowerInvariant()}. " +
                $"Allowed (any casing): {string.Join(", ", allowed)}.",
                [ctx.MemberName!]);
    }
}
