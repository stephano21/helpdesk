using Helpdesk.Domain.Abstractions;
using Helpdesk.Infrastructure.Services;

namespace Helpdesk.Api.Auth;

/// <summary>
/// Fija la empresa activa a partir del token. Al no aceptar la empresa por cabecera ni por
/// parámetro, ningún usuario puede consultar datos de una empresa para la que no tenga token.
/// </summary>
public class TenantMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenant)
    {
        var claim = context.User.FindFirst(HelpdeskClaims.CompanyId)?.Value;
        if (Guid.TryParse(claim, out var companyId)) tenant.SetCompany(companyId);

        await next(context);
    }
}

public static class TenantMiddlewareExtensions
{
    public static IApplicationBuilder UseTenantResolution(this IApplicationBuilder app) =>
        app.UseMiddleware<TenantMiddleware>();
}
