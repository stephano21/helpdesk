using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Helpdesk.Api.Auth;

public class ApiKeyAuthenticationOptions : AuthenticationSchemeOptions
{
    public const string Scheme = "ApiKey";
    public const string HeaderName = "X-Api-Key";
}

/// <summary>
/// Autenticación de la API pública. La clave viaja en X-Api-Key; en base sólo se guarda su hash,
/// y la empresa se deduce de la propia clave, nunca del cliente.
/// </summary>
public class ApiKeyAuthenticationHandler(
    IOptionsMonitor<ApiKeyAuthenticationOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    HelpdeskDbContext db,
    ITenantContext tenant) : AuthenticationHandler<ApiKeyAuthenticationOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiKeyAuthenticationOptions.HeaderName, out var provided))
            return AuthenticateResult.NoResult();

        var rawKey = provided.ToString();
        if (string.IsNullOrWhiteSpace(rawKey)) return AuthenticateResult.Fail("Clave de API vacía.");

        var hash = HashKey(rawKey);
        tenant.SetBypass(true);
        var apiKey = await db.ApiKeys.Include(k => k.Company).FirstOrDefaultAsync(k => k.KeyHash == hash);
        tenant.SetBypass(false);

        if (apiKey is null || !apiKey.IsActive) return AuthenticateResult.Fail("Clave de API inválida.");
        if (apiKey.ExpiresAt is { } expiry && expiry < DateTimeOffset.UtcNow)
            return AuthenticateResult.Fail("Clave de API expirada.");

        tenant.SetCompany(apiKey.CompanyId);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, apiKey.Id.ToString()),
            new(ClaimTypes.Name, $"api-key:{apiKey.Name}"),
            new(HelpdeskClaims.CompanyId, apiKey.CompanyId.ToString())
        };
        claims.AddRange(apiKey.Scopes
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(scope => new Claim("scope", scope)));

        // Registro de uso best-effort: no debe tumbar la petición si falla.
        apiKey.LastUsedAt = DateTimeOffset.UtcNow;
        try { await db.SaveChangesAsync(); }
        catch (Exception ex) { Logger.LogWarning(ex, "No se pudo registrar el uso de la clave de API {KeyId}", apiKey.Id); }

        var identity = new ClaimsIdentity(claims, ApiKeyAuthenticationOptions.Scheme);
        var principal = new ClaimsPrincipal(identity);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, ApiKeyAuthenticationOptions.Scheme));
    }

    /// <summary>SHA-256 en hexadecimal. La clave en claro sólo existe en el momento de crearla.</summary>
    public static string HashKey(string key) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
