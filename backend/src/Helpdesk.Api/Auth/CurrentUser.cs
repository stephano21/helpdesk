using System.Security.Claims;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Infrastructure.Services;

namespace Helpdesk.Api.Auth;

/// <summary>Lee el usuario de la petición desde los claims del token. En tareas de fondo devuelve nulos.</summary>
public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? Principal?.FindFirstValue("sub"), out var id) ? id : null;

    public string? Email => Principal?.FindFirstValue(ClaimTypes.Email) ?? Principal?.FindFirstValue("email");

    public string? FullName => Principal?.FindFirstValue(ClaimTypes.Name) ?? Principal?.FindFirstValue("name");

    public bool IsSuperAdmin => Principal?.FindFirstValue(HelpdeskClaims.SuperAdmin) == "true";

    public string? CompanyRole => Principal?.FindFirstValue(HelpdeskClaims.CompanyRole);

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
