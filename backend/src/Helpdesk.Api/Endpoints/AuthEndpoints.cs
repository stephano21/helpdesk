using Helpdesk.Api.Auth;
using Helpdesk.Api.Common;
using Helpdesk.Api.Contracts;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Autenticación");

        group.MapPost("/login", LoginAsync).AllowAnonymous();
        group.MapPost("/refresh", RefreshAsync).AllowAnonymous();
        group.MapPost("/logout", LogoutAsync).AllowAnonymous();
        group.MapPost("/switch-company", SwitchCompanyAsync).RequireAuthorization();
        group.MapGet("/me", MeAsync).RequireAuthorization();
        group.MapPost("/change-password", ChangePasswordAsync).RequireAuthorization();
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request, HelpdeskDbContext db, IPasswordHasher hasher,
        IJwtTokenService tokens, ITenantContext tenant, ICurrentUser currentUser, CancellationToken ct)
    {
        tenant.SetBypass(true);
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await db.Users
            .Include(u => u.Companies).ThenInclude(uc => uc.Company)
            .FirstOrDefaultAsync(u => u.Email == email, ct);

        // Mensaje único para credenciales incorrectas: no revela si el correo existe.
        if (user is null || !user.IsActive || !hasher.Verify(request.Password, user.PasswordHash))
            return TypedResults.Problem("Correo o contraseña incorrectos.", statusCode: StatusCodes.Status401Unauthorized);

        var memberships = user.Companies.Where(uc => uc.Company.IsActive).ToList();
        if (memberships.Count == 0 && !user.IsSuperAdmin)
            return TypedResults.Problem("El usuario no tiene empresas asignadas.", statusCode: StatusCodes.Status403Forbidden);

        var selected = request.CompanyId is { } requested
            ? memberships.FirstOrDefault(m => m.CompanyId == requested)
            : memberships.FirstOrDefault(m => m.IsDefault) ?? memberships.FirstOrDefault();

        if (request.CompanyId is not null && selected is null)
            return TypedResults.Problem("No tiene acceso a la empresa solicitada.", statusCode: StatusCodes.Status403Forbidden);

        user.LastLoginAt = DateTimeOffset.UtcNow;
        var response = await IssueTokensAsync(db, tokens, user, memberships, selected, currentUser.IpAddress, ct);
        return TypedResults.Ok(response);
    }

    private static async Task<IResult> RefreshAsync(
        RefreshRequest request, HelpdeskDbContext db, IJwtTokenService tokens,
        ITenantContext tenant, ICurrentUser currentUser, CancellationToken ct)
    {
        tenant.SetBypass(true);
        var hash = tokens.HashRefreshToken(request.RefreshToken);

        var stored = await db.RefreshTokens
            .Include(t => t.User).ThenInclude(u => u.Companies).ThenInclude(uc => uc.Company)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored is null || !stored.IsActive || !stored.User.IsActive)
            return TypedResults.Problem("Sesión expirada, vuelva a iniciar sesión.", statusCode: StatusCodes.Status401Unauthorized);

        // Rotación: el token usado se revoca y se entrega uno nuevo.
        stored.RevokedAt = DateTimeOffset.UtcNow;

        var memberships = stored.User.Companies.Where(uc => uc.Company.IsActive).ToList();
        var selected = memberships.FirstOrDefault(m => m.IsDefault) ?? memberships.FirstOrDefault();
        var response = await IssueTokensAsync(db, tokens, stored.User, memberships, selected, currentUser.IpAddress, ct);
        return TypedResults.Ok(response);
    }

    private static async Task<IResult> LogoutAsync(
        RefreshRequest request, HelpdeskDbContext db, IJwtTokenService tokens, ITenantContext tenant, CancellationToken ct)
    {
        tenant.SetBypass(true);
        var hash = tokens.HashRefreshToken(request.RefreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored is not null)
        {
            stored.RevokedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }

    /// <summary>Cambia la empresa activa emitiendo un token nuevo; el anterior sigue atado a la empresa previa.</summary>
    private static async Task<IResult> SwitchCompanyAsync(
        SwitchCompanyRequest request, HttpContext http, HelpdeskDbContext db,
        IJwtTokenService tokens, ITenantContext tenant, ICurrentUser currentUser, CancellationToken ct)
    {
        tenant.SetBypass(true);
        var userId = http.User.UserId();

        var user = await db.Users
            .Include(u => u.Companies).ThenInclude(uc => uc.Company)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null) return TypedResults.Unauthorized();

        var memberships = user.Companies.Where(uc => uc.Company.IsActive).ToList();
        var selected = memberships.FirstOrDefault(m => m.CompanyId == request.CompanyId);
        if (selected is null)
            return TypedResults.Problem("No tiene acceso a esa empresa.", statusCode: StatusCodes.Status403Forbidden);

        var response = await IssueTokensAsync(db, tokens, user, memberships, selected, currentUser.IpAddress, ct);
        return TypedResults.Ok(response);
    }

    private static async Task<IResult> MeAsync(HttpContext http, HelpdeskDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        tenant.SetBypass(true);
        var userId = http.User.UserId();

        var user = await db.Users
            .Include(u => u.Companies).ThenInclude(uc => uc.Company)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null) return TypedResults.Unauthorized();

        return TypedResults.Ok(new
        {
            user = new AuthUser(user.Id, user.Email, user.FullName, user.IsSuperAdmin, user.MustChangePassword),
            companies = user.Companies.Select(uc => new AuthCompany(
                uc.CompanyId, uc.Company.Code, uc.Company.Name, uc.Role.ToString(), uc.Company.PrimaryColor)).ToList(),
            activeCompanyId = http.User.FindFirst(HelpdeskClaims.CompanyId)?.Value
        });
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request, HttpContext http, HelpdeskDbContext db,
        IPasswordHasher hasher, ITenantContext tenant, CancellationToken ct)
    {
        if (request.NewPassword.Length < 10)
            return TypedResults.Problem("La nueva contraseña debe tener al menos 10 caracteres.", statusCode: 400);

        tenant.SetBypass(true);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == http.User.UserId(), ct);
        if (user is null) return TypedResults.Unauthorized();

        if (!hasher.Verify(request.CurrentPassword, user.PasswordHash))
            return TypedResults.Problem("La contraseña actual no es correcta.", statusCode: 400);

        user.PasswordHash = hasher.Hash(request.NewPassword);
        user.MustChangePassword = false;

        // Cerrar las demás sesiones tras cambiar la contraseña.
        var sessions = await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null).ToListAsync(ct);
        foreach (var session in sessions) session.RevokedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<AuthResponse> IssueTokensAsync(
        HelpdeskDbContext db, IJwtTokenService tokens, User user,
        List<UserCompany> memberships, UserCompany? selected, string? ip, CancellationToken ct)
    {
        var companyIds = memberships.Select(m => m.CompanyId).ToList();
        var (accessToken, expiresAt) = tokens.CreateAccessToken(
            user, selected?.CompanyId, selected?.Role.ToString(), companyIds);

        var (refreshToken, refreshHash, refreshExpiry) = tokens.CreateRefreshToken();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            ExpiresAt = refreshExpiry,
            CreatedByIp = ip
        });

        await db.SaveChangesAsync(ct);

        return new AuthResponse(
            accessToken,
            refreshToken,
            expiresAt,
            new AuthUser(user.Id, user.Email, user.FullName, user.IsSuperAdmin, user.MustChangePassword),
            memberships.Select(m => new AuthCompany(
                m.CompanyId, m.Company.Code, m.Company.Name, m.Role.ToString(), m.Company.PrimaryColor)).ToList(),
            selected?.CompanyId);
    }
}
