using System.Security.Claims;
using Helpdesk.Infrastructure.Services;

namespace Helpdesk.Api.Common;

/// <summary>Página de resultados devuelta por los listados.</summary>
public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(Total / (double)PageSize);
}

public static class HttpContextExtensions
{
    /// <summary>Empresa activa según el token; los endpoints la exigen siempre.</summary>
    public static Guid CompanyId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(HelpdeskClaims.CompanyId), out var id)
            ? id
            : throw new InvalidOperationException("La sesión no tiene una empresa activa.");

    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out var id)
            ? id
            : throw new InvalidOperationException("Token sin identificador de usuario.");

    public static IEnumerable<Guid> AccessibleCompanyIds(this ClaimsPrincipal user) =>
        (user.FindFirstValue(HelpdeskClaims.Companies) ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => Guid.TryParse(value, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty);
}

/// <summary>Utilidades de paginación con topes para evitar consultas ilimitadas.</summary>
public static class Paging
{
    public const int MaxPageSize = 200;

    /// <summary>
    /// Tope de filas por exportación. No es un capricho: sin él, un filtro mal puesto arma en
    /// memoria un libro de cientos de miles de filas y tumba la API. Al alcanzarlo el archivo sale
    /// igual, recortado y avisándolo dentro.
    /// </summary>
    public const int MaxExportRows = 20_000;

    public static (int Page, int PageSize) Normalize(int? page, int? pageSize) =>
        (Math.Max(1, page ?? 1), Math.Clamp(pageSize ?? 25, 1, MaxPageSize));
}
