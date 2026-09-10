using Helpdesk.Domain.Abstractions;

namespace Helpdesk.Infrastructure.Multitenancy;

/// <summary>Implementación con alcance de petición (o de scope, en las tareas de fondo).</summary>
public class TenantContext : ITenantContext
{
    public Guid? CompanyId { get; private set; }
    public bool BypassCompanyFilter { get; private set; }

    public void SetCompany(Guid? companyId) => CompanyId = companyId;
    public void SetBypass(bool bypass) => BypassCompanyFilter = bypass;
}
