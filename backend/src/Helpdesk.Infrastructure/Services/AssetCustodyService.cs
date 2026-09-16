using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Infrastructure.Services;

/// <summary>Equipos que pasan a estar en uso en una ubicación de la oficina.</summary>
public record PlaceInServiceRequest(
    Guid LocationId,
    IReadOnlyList<Guid> AssetIds,
    /// <summary>Día en que quedaron instalados. Por omisión, hoy.</summary>
    DateOnly? Date = null,
    string? Notes = null);

/// <summary>Equipos que salen de servicio y vuelven al inventario.</summary>
public record RemoveFromServiceRequest(
    Guid LocationId,
    IReadOnlyList<RemoveFromServiceLine> Lines,
    DateOnly? Date = null,
    string? Notes = null);

public record RemoveFromServiceLine(
    Guid AssignmentId,
    AssetCondition ConditionOnReturn = AssetCondition.Good,
    AssetStatus NewStatus = AssetStatus.Available);

/// <summary>
/// Custodia de área sin acta: el televisor que se atornilla en la sala de reuniones no lo recibe
/// nadie en mano, y emitir una entrega personal por él obligaría a devolverlo y volver a
/// entregarlo cada vez que esa persona cambia de puesto, por un equipo que nunca se movió.
///
/// La tenencia que abre es la misma fila de <see cref="AssetAssignment"/> que abre un acta —el
/// histórico del equipo sigue siendo uno solo—, sólo que apunta a la ubicación y queda respaldada
/// por la bitácora en vez de por un PDF firmado. Cuando sí se quiere la firma del responsable del
/// área, la vía es <see cref="IActaService.CreateDeliveryAsync"/> con la ubicación como receptor.
/// </summary>
public interface IAssetCustodyService
{
    Task<IReadOnlyList<AssetAssignment>> PlaceInServiceAsync(
        Guid companyId, PlaceInServiceRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<AssetAssignment>> RemoveFromServiceAsync(
        Guid companyId, RemoveFromServiceRequest request, CancellationToken ct = default);
}

public class AssetCustodyService(
    HelpdeskDbContext db,
    IWebhookDispatcher webhooks,
    ICurrentUser currentUser) : IAssetCustodyService
{
    public async Task<IReadOnlyList<AssetAssignment>> PlaceInServiceAsync(
        Guid companyId, PlaceInServiceRequest request, CancellationToken ct = default)
    {
        if (request.AssetIds.Count == 0)
            throw new InvalidOperationException("Indique al menos un equipo.");

        var location = await db.Locations
            .Include(l => l.ResponsibleEmployee)
            .FirstOrDefaultAsync(l => l.Id == request.LocationId, ct)
            ?? throw new InvalidOperationException("La ubicación no existe en esta empresa.");

        if (!location.IsActive)
            throw new InvalidOperationException($"«{location.Name}» está desactivada; reactívela antes de poner equipos en servicio.");

        var assets = await db.Assets
            .Where(a => request.AssetIds.Contains(a.Id))
            .ToListAsync(ct);

        if (assets.Count != request.AssetIds.Count)
            throw new InvalidOperationException("Uno o más equipos no existen en esta empresa.");

        var held = assets.Where(a => ActaService.IsHeld(a.Status)).Select(a => a.AssetTag).ToList();
        if (held.Count > 0)
            throw new InvalidOperationException(
                $"Equipos ya bajo custodia, primero registre su devolución o retiro de servicio: {string.Join(", ", held)}");

        var occurredAt = MomentOf(request.Date);
        var opened = new List<AssetAssignment>(assets.Count);

        foreach (var asset in assets)
        {
            var assignment = new AssetAssignment
            {
                CompanyId = companyId,
                AssetId = asset.Id,
                LocationId = location.Id,
                ResponsibleEmployeeId = location.ResponsibleEmployeeId,
                AssignedAt = occurredAt,
                ConditionOnDelivery = asset.Condition,
                Status = AssignmentStatus.Active,
                Notes = request.Notes
            };
            db.AssetAssignments.Add(assignment);

            asset.Status = AssetStatus.InService;
            asset.CurrentAssignmentId = assignment.Id;
            asset.LocationId = location.Id;

            db.AssetEvents.Add(new AssetEvent
            {
                CompanyId = companyId,
                AssetId = asset.Id,
                Type = AssetEventType.PlacedInService,
                Description = $"En servicio en {location.Name}{Responsible(location)}",
                EmployeeId = location.ResponsibleEmployeeId,
                OccurredAt = occurredAt,
                PerformedBy = currentUser.FullName
            });

            opened.Add(assignment);
        }

        await db.SaveChangesAsync(ct);

        await webhooks.EnqueueAsync(companyId, WebhookEventType.AssetAssigned, new
        {
            actaNumber = (string?)null,
            employee = (string?)null,
            location = location.Name,
            assets = assets.Select(a => new { a.AssetTag, a.Name, a.SerialNumber })
        }, ct);
        await db.SaveChangesAsync(ct);

        return opened;
    }

    public async Task<IReadOnlyList<AssetAssignment>> RemoveFromServiceAsync(
        Guid companyId, RemoveFromServiceRequest request, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new InvalidOperationException("Indique al menos un equipo.");

        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == request.LocationId, ct)
            ?? throw new InvalidOperationException("La ubicación no existe en esta empresa.");

        var ids = request.Lines.Select(l => l.AssignmentId).ToList();
        var assignments = await db.AssetAssignments
            .Include(a => a.Asset)
            .Where(a => ids.Contains(a.Id) && a.LocationId == location.Id)
            .ToListAsync(ct);

        if (assignments.Count != request.Lines.Count)
            throw new InvalidOperationException("Una o más tenencias no existen o no pertenecen a esta ubicación.");

        var closed = assignments.Where(a => a.Status != AssignmentStatus.Active).Select(a => a.Asset.AssetTag).ToList();
        if (closed.Count > 0)
            throw new InvalidOperationException($"Estas tenencias ya fueron cerradas: {string.Join(", ", closed)}");

        var occurredAt = MomentOf(request.Date);

        foreach (var line in request.Lines)
        {
            var assignment = assignments.First(a => a.Id == line.AssignmentId);
            var asset = assignment.Asset;

            assignment.Status = AssignmentStatus.Returned;
            assignment.ReturnedAt = occurredAt;
            assignment.ConditionOnReturn = line.ConditionOnReturn;
            assignment.ReturnNotes = request.Notes;

            asset.Condition = line.ConditionOnReturn;
            asset.Status = line.NewStatus;
            asset.CurrentAssignmentId = null;

            db.AssetEvents.Add(new AssetEvent
            {
                CompanyId = companyId,
                AssetId = asset.Id,
                Type = AssetEventType.RemovedFromService,
                Description =
                    $"Retirado de servicio en {location.Name} en estado {Describe(line.ConditionOnReturn)}",
                EmployeeId = assignment.ResponsibleEmployeeId,
                OccurredAt = occurredAt,
                PerformedBy = currentUser.FullName
            });
        }

        await db.SaveChangesAsync(ct);

        await webhooks.EnqueueAsync(companyId, WebhookEventType.AssetReturned, new
        {
            actaNumber = (string?)null,
            employee = (string?)null,
            location = location.Name,
            assets = assignments.Select(a => new { a.Asset.AssetTag, a.Asset.Name, a.Asset.SerialNumber })
        }, ct);
        await db.SaveChangesAsync(ct);

        return assignments;
    }

    private static string Responsible(Location location) =>
        location.ResponsibleEmployee is null ? string.Empty : $", bajo responsabilidad de {location.ResponsibleEmployee.FullName}";

    /// <summary>
    /// Igual que en las actas: una fecha de hoy usa la hora real, y una pasada se ancla al mediodía
    /// para que el cambio de huso no corra el registro al día anterior.
    /// </summary>
    private static DateTimeOffset MomentOf(DateOnly? date)
    {
        if (date is not { } value || value == DateOnly.FromDateTime(DateTime.UtcNow.Date))
            return DateTimeOffset.UtcNow;

        return new DateTimeOffset(value.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
    }

    private static string Describe(AssetCondition condition) => condition switch
    {
        AssetCondition.New => "Nuevo",
        AssetCondition.Good => "Bueno",
        AssetCondition.Fair => "Regular",
        AssetCondition.Poor => "Malo",
        AssetCondition.Damaged => "Dañado",
        _ => condition.ToString()
    };
}
