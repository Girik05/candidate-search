using System.ComponentModel.DataAnnotations;
using CandidateSearch.Api.Common;

namespace CandidateSearch.Api.Features.Auth;

/// <summary>
/// Matches the brief's documented payload: email + password are the only
/// required fields. Profile fields are accepted if supplied so a candidate
/// can register and be searchable in one call, but are not mandatory.
/// </summary>
public record RegisterRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public string Email { get; init; } = null!;

    [Required, StrongPassword]
    public string Password { get; init; } = null!;

    [MaxLength(200)]  public string? Name { get; init; }
    public DateOnly? DateOfBirth { get; init; }
    [MaxLength(32), InVocabulary(Vocabulary.Gender)]    public string? Gender { get; init; }
    [MaxLength(128)]                                    public string? Location { get; init; }
    [MaxLength(64), InVocabulary(Vocabulary.Education)] public string? Education { get; init; }
}

public record LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = null!;

    [Required]
    public string Password { get; init; } = null!;
}

/// <summary>Shape required by the brief: token + expiresIn in seconds.</summary>
public record AuthResponse(string Token, int ExpiresIn);

public record RegisterResponse(int Id, string Email);
