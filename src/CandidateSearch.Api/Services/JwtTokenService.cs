using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using CandidateSearch.Api.Domain;
using Microsoft.IdentityModel.Tokens;

namespace CandidateSearch.Api.Services;

public class JwtOptions
{
    public string Issuer { get; set; } = null!;
    public string Audience { get; set; } = null!;
    public string SigningKey { get; set; } = null!;
    public int ExpiresInSeconds { get; set; } = 3600;
}

public interface IJwtTokenService
{
    AuthResult Create(Candidate candidate);
}

public record AuthResult(string Token, int ExpiresIn);

public class JwtTokenService : IJwtTokenService
{
    private readonly JwtOptions _o;
    public JwtTokenService(JwtOptions o) => _o = o;

    public AuthResult Create(Candidate c)
    {
        // One source of truth for lifetime: the number returned as expiresIn is
        // the same number used to build exp, so they cannot drift apart.
        var lifetime = TimeSpan.FromSeconds(_o.ExpiresInSeconds);
        var now = DateTime.UtcNow;

        var claims = new List<Claim>
        {
            // Task 2/3 read the candidate id from here to exclude self from search.
            new(JwtRegisteredClaimNames.Sub, c.Id.ToString()),
            new(ClaimTypes.NameIdentifier, c.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, c.Email),
            new("tenant_id", c.TenantId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_o.SigningKey));
        var token = new JwtSecurityToken(
            issuer: _o.Issuer,
            audience: _o.Audience,
            claims: claims,
            notBefore: now,
            expires: now.Add(lifetime),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new AuthResult(new JwtSecurityTokenHandler().WriteToken(token), _o.ExpiresInSeconds);
    }
}
