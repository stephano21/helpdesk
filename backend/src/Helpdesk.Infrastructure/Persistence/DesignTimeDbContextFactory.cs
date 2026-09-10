using Helpdesk.Domain.Abstractions;
using Helpdesk.Infrastructure.Multitenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Helpdesk.Infrastructure.Persistence;

/// <summary>
/// Permite a `dotnet ef` construir el contexto sin levantar la aplicación.
/// La cadena de conexión no necesita ser válida para generar migraciones.
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<HelpdeskDbContext>
{
    public HelpdeskDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Port=5432;Database=helpdesk;Username=helpdesk;Password=helpdesk";

        var options = new DbContextOptionsBuilder<HelpdeskDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new HelpdeskDbContext(options, new TenantContext(), new DesignTimeUser());
    }

    private sealed class DesignTimeUser : ICurrentUser
    {
        public Guid? UserId => null;
        public string? Email => null;
        public string? FullName => "migrations";
        public bool IsSuperAdmin => true;
        public string? CompanyRole => null;
        public string? IpAddress => null;
    }
}
