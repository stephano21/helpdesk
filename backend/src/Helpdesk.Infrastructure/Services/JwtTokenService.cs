using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Helpdesk.Domain.Entities;
using Helpdesk.Infrastructure.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Helpdesk.Infrastructure.Services;

/// <summary>Claims propios del sistema, además de los estándar.</summary>
public static class HelpdeskClaims
{
    public const string CompanyId = "company_id";
    public const string CompanyRole = "company_role";
    public const string SuperAdmin = "superadmin";
    /// <summary>CSV de empresas a las que el usuario tiene acceso.</summary>
    public const string Companies = "companies";
}

public interface IJwtTokenService
{
    /// <summary>Emite un access token ligado a la empresa activa; cambiar de empresa exige un token nuevo.</summary>
    (string Token, DateTimeOffset ExpiresAt) CreateAccessToken(User user, Guid? companyId, string? companyRole, IEnumerable<Guid> companyIds);
    (string Token, string Hash, DateTimeOffset ExpiresAt) CreateRefreshToken();
    string HashRefreshToken(string token);
}

public class JwtTokenService(IOptions<JwtOptions> options) : IJwtTokenService
{
    private readonly JwtOptions _options = options.Value;

    public (string Token, DateTimeOffset ExpiresAt) CreateAccessToken(
        User user, Guid? companyId, string? companyRole, IEnumerable<Guid> companyIds)
    {
        var expires = DateTimeOffset.UtcNow.AddMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Name, user.FullName),
            new(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString()),
            new(HelpdeskClaims.SuperAdmin, user.IsSuperAdmin ? "true" : "false"),
            new(HelpdeskClaims.Companies, string.Join(',', companyIds))
        };

        if (companyId is { } cid) claims.Add(new Claim(HelpdeskClaims.CompanyId, cid.ToString()));
        if (companyRole is not null)
        {
            claims.Add(new Claim(HelpdeskClaims.CompanyRole, companyRole));
            claims.Add(new Claim(ClaimTypes.Role, companyRole));
        }
        if (user.IsSuperAdmin) claims.Add(new Claim(ClaimTypes.Role, "SuperAdmin"));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key));
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public (string Token, string Hash, DateTimeOffset ExpiresAt) CreateRefreshToken()
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        return (token, HashRefreshToken(token), DateTimeOffset.UtcNow.AddDays(_options.RefreshTokenDays));
    }

    public string HashRefreshToken(string token) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
