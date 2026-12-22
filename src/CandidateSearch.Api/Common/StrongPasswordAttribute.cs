using System.ComponentModel.DataAnnotations;

namespace CandidateSearch.Api.Common;

/// <summary>
/// Password strength rule. Written as an attribute so the failure comes back
/// inside the same ValidationProblemDetails body as every other field error,
/// rather than as a one-off check inside the controller.
/// </summary>
public class StrongPasswordAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext ctx)
    {
        if (value is not string p || string.IsNullOrWhiteSpace(p))
            return new ValidationResult("Password is required.");

        var problems = new List<string>();
        if (p.Length < 8) problems.Add("at least 8 characters");
        if (!p.Any(char.IsUpper)) problems.Add("an uppercase letter");
        if (!p.Any(char.IsLower)) problems.Add("a lowercase letter");
        if (!p.Any(char.IsDigit)) problems.Add("a digit");
        if (p.All(char.IsLetterOrDigit)) problems.Add("a special character");

        return problems.Count == 0
            ? ValidationResult.Success
            : new ValidationResult($"Password must contain {string.Join(", ", problems)}.");
    }
}
