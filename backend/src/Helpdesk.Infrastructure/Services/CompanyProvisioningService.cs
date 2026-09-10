using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Infrastructure.Services;

/// <summary>
/// Deja una empresa lista para operar: colas de soporte y políticas de SLA.
/// Lo usan por igual la siembra inicial y el alta de una empresa nueva desde el panel,
/// para que una empresa creada a mano no nazca sin reloj de SLA.
/// </summary>
public interface ICompanyProvisioningService
{
    Task ProvisionDefaultsAsync(Guid companyId, CancellationToken ct = default);
}

public class CompanyProvisioningService(HelpdeskDbContext db) : ICompanyProvisioningService
{
    public async Task ProvisionDefaultsAsync(Guid companyId, CancellationToken ct = default)
    {
        await SeedSlaPoliciesAsync(companyId, ct);
        await SeedTicketCategoriesAsync(companyId, ct);
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedSlaPoliciesAsync(Guid companyId, CancellationToken ct)
    {
        if (await db.SlaPolicies.IgnoreQueryFilters().AnyAsync(p => p.CompanyId == companyId, ct)) return;

        (string Name, TicketPriority Priority, int First, int Resolution, bool IsDefault)[] policies =
        [
            ("Crítica - 1h / 4h", TicketPriority.Critical, 60, 240, false),
            ("Alta - 2h / 8h", TicketPriority.High, 120, 480, false),
            ("Media - 4h / 24h", TicketPriority.Medium, 240, 1440, true),
            ("Baja - 8h / 72h", TicketPriority.Low, 480, 4320, false)
        ];

        foreach (var (name, priority, first, resolution, isDefault) in policies)
        {
            db.SlaPolicies.Add(new SlaPolicy
            {
                CompanyId = companyId,
                Name = name,
                Priority = priority,
                FirstResponseMinutes = first,
                ResolutionMinutes = resolution,
                // Lo crítico corre también fuera de horario; el resto espera a la jornada siguiente.
                BusinessHoursOnly = priority != TicketPriority.Critical,
                IsDefault = isDefault
            });
        }
    }

    private async Task SeedTicketCategoriesAsync(Guid companyId, CancellationToken ct)
    {
        if (await db.TicketCategories.IgnoreQueryFilters().AnyAsync(c => c.CompanyId == companyId, ct)) return;

        (string Name, TicketPriority Priority, string Color)[] categories =
        [
            ("Hardware", TicketPriority.High, "#DC2626"),
            ("Software y licencias", TicketPriority.Medium, "#2563EB"),
            ("Redes y conectividad", TicketPriority.High, "#7C3AED"),
            ("Accesos y credenciales", TicketPriority.Medium, "#0891B2"),
            ("Correo electrónico", TicketPriority.Medium, "#EA580C"),
            ("Solicitud de equipo", TicketPriority.Low, "#16A34A"),
            ("Otros", TicketPriority.Low, "#64748B")
        ];

        var order = 0;
        foreach (var (name, priority, color) in categories)
        {
            db.TicketCategories.Add(new TicketCategory
            {
                CompanyId = companyId,
                Name = name,
                DefaultPriority = priority,
                Color = color,
                SortOrder = order += 10
            });
        }
    }
}
