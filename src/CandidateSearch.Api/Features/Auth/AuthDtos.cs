using System.ComponentModel.DataAnnotations;
using CandidateSearch.Api.Common;

namespace CandidateSearch.Api.Features.Auth;

/// <summary>
/// email + password + tenant are required. Profile fields are accepted if
/// supplied so a candidate can register and be searchable in one call, but
/// are not mandatory.
/// </summary>
public record RegisterRequest
{
    /// <summary>
    /// The tenant's slug (e.g. "alpha"), resolved against the tenants table.
    /// Registration and login are the only places a tenant comes from request
    /// input; every later request takes it from the signed JWT claim.
    /// </summary>
    [Required, MaxLength(63)]
    public string Tenant { get; init; } = null!;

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
    /// <summary>
    /// The tenant's slug. Required because email is unique only per tenant:
    /// the same address can be two different accounts in two tenants.
    /// </summary>
    [Required, MaxLength(63)]
    public string Tenant { get; init; } = null!;

    [Required, EmailAddress]
    public string Email { get; init; } = null!;

    [Required]
    public string Password { get; init; } = null!;
}

/// <summary>Shape required by the brief: token + expiresIn in seconds.</summary>
public record AuthResponse(string Token, int ExpiresIn);

public record RegisterResponse(int Id, string Email);
