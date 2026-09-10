namespace Helpdesk.Domain.Abstractions;

/// <summary>
/// Empresa activa de la petición en curso. El DbContext la usa para el filtro global
/// sobre <c>CompanyId</c>, de modo que ninguna consulta pueda cruzar datos entre empresas por descuido.
/// </summary>
public interface ITenantContext
{
    /// <summary>Empresa seleccionada; null cuando aún no se resolvió (login, endpoints públicos).</summary>
    Guid? CompanyId { get; }

    /// <summary>Desactiva el filtro global. Sólo para superadmin en vistas consolidadas y para tareas de fondo.</summary>
    bool BypassCompanyFilter { get; }

    void SetCompany(Guid? companyId);
    void SetBypass(bool bypass);
}

/// <summary>Usuario autenticado de la petición en curso.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    string? Email { get; }
    string? FullName { get; }
    bool IsSuperAdmin { get; }
    string? IpAddress { get; }
    /// <summary>Rol dentro de la empresa activa, en texto (Employee/Technician/CompanyAdmin).</summary>
    string? CompanyRole { get; }
}
