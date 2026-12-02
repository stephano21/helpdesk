using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Infrastructure.Services;

/// <summary>
/// Datos de entrada para emitir un acta de entrega. Recibe una persona —custodia personal— o una
/// ubicación —custodia de área, que firma su responsable—; exactamente uno de los dos.
/// </summary>
public record DeliveryActaRequest(
    Guid? ReceiverEmployeeId,
    IReadOnlyList<Guid> AssetIds,
    DateOnly? ActaDate = null,
    string? City = null,
    string? Observations = null,
    string? EmitterName = null,
    string? EmitterPosition = null,
    DateTimeOffset? ExpectedReturnAt = null,
    bool IssueImmediately = true,
    /// <summary>Datos de un acta anterior al sistema; null para una entrega normal.</summary>
    LegacyActaInfo? Legacy = null,
    /// <summary>Ubicación que recibe, en lugar de una persona. Excluyente con ReceiverEmployeeId.</summary>
    Guid? LocationId = null,
    /// <summary>Acta anulada a la que ésta sustituye, cuando se emite para corregirla.</summary>
    Guid? ReplacesActaId = null);

/// <summary>Datos de entrada para emitir un acta de devolución. Las condiciones son por asignación.</summary>
public record ReturnActaRequest(
    Guid? EmployeeId,
    IReadOnlyList<ReturnActaLine> Lines,
    DateOnly? ActaDate = null,
    string? City = null,
    string? Observations = null,
    string? ReceiverName = null,
    string? ReceiverPosition = null,
    bool IssueImmediately = true,
    /// <summary>Datos de un acta anterior al sistema; null para una devolución normal.</summary>
    LegacyActaInfo? Legacy = null,
    /// <summary>Ubicación que devuelve, en lugar de una persona. Excluyente con EmployeeId.</summary>
    Guid? LocationId = null,
    /// <summary>Acta anulada a la que ésta sustituye, cuando se emite para corregirla.</summary>
    Guid? ReplacesActaId = null);

public record ReturnActaLine(Guid AssignmentId, AssetCondition ConditionOnReturn, AssetStatus NewStatus = AssetStatus.Available, string? Notes = null);

/// <summary>
/// Numeración de un acta que ya existía en papel. Se indica el número completo tal como está
/// impreso, o sólo el correlativo para que el sistema lo formatee con el prefijo de la empresa.
/// </summary>
public record LegacyActaInfo(string? Number = null, int? Sequence = null);

/// <summary>Ciclo de vida de las actas y su efecto sobre el inventario.</summary>
/// <summary>Campos impresos que se pueden corregir mientras el acta no esté firmada en papel.</summary>
public record UpdateActaRequest(
    string? City = null,
    DateOnly? ActaDate = null,
    string? EmitterName = null,
    string? EmitterPosition = null,
    string? ReceiverName = null,
    string? ReceiverPosition = null,
    string? Observations = null);

public interface IActaService
{
    Task<Acta> CreateDeliveryAsync(Guid companyId, DeliveryActaRequest request, CancellationToken ct = default);
    Task<Acta> CreateReturnAsync(Guid companyId, ReturnActaRequest request, CancellationToken ct = default);
    Task<Acta> RegeneratePdfAsync(Guid actaId, CancellationToken ct = default);

    /// <summary>Corrige los datos impresos de un acta ya emitida y vuelve a generar su PDF.</summary>
    Task<Acta> UpdateAsync(Guid actaId, UpdateActaRequest request, CancellationToken ct = default);

    /// <summary>
    /// Vuelve a copiar al acta los datos actuales de la persona y de los equipos. Sirve cuando la
    /// ficha se corrigió después de emitirla —un cargo mal escrito, una serie que faltaba—.
    /// </summary>
    Task<Acta> SyncFromRecordsAsync(Guid actaId, CancellationToken ct = default);
    Task<Acta> SignAsync(Guid actaId, bool isEmitter, byte[] signaturePng, CancellationToken ct = default);

    /// <summary>
    /// Quita la firma de una sola parte, dejando la otra intacta. Sirve cuando se firmó en el
    /// lado equivocado: descartar ambas obligaría a que quien sí firmó bien lo volviera a hacer.
    /// </summary>
    Task<Acta> RemoveSignatureAsync(Guid actaId, bool isEmitter, CancellationToken ct = default);
    Task<Acta> AttachSignedScanAsync(Guid actaId, Stream content, string fileName, CancellationToken ct = default);
    Task<Acta> VoidAsync(Guid actaId, string reason, CancellationToken ct = default);
}

public class ActaService(
    HelpdeskDbContext db,
    INumberSequenceService sequences,
    IActaPdfGenerator pdfGenerator,
    ISignatureImageProcessor signatureProcessor,
    IFileStorage storage,
    IWebhookDispatcher webhooks,
    ICurrentUser currentUser) : IActaService
{
    public async Task<Acta> CreateDeliveryAsync(Guid companyId, DeliveryActaRequest request, CancellationToken ct = default)
    {
        if (request.AssetIds.Count == 0)
            throw new InvalidOperationException("El acta debe incluir al menos un equipo.");

        var company = await GetCompanyAsync(companyId, ct);
        var party = await ResolvePartyAsync(request.ReceiverEmployeeId, request.LocationId, ct);
        await EnsureReplaceableAsync(request.ReplacesActaId, ct);

        var assets = await db.Assets
            .Include(a => a.Category)
            .Where(a => request.AssetIds.Contains(a.Id))
            .ToListAsync(ct);

        if (assets.Count != request.AssetIds.Count)
            throw new InvalidOperationException("Uno o más equipos no existen en esta empresa.");

        var alreadyHeld = assets.Where(a => IsHeld(a.Status)).Select(a => a.AssetTag).ToList();
        if (alreadyHeld.Count > 0)
            throw new InvalidOperationException($"Equipos ya bajo custodia, primero registre su devolución o retiro de servicio: {string.Join(", ", alreadyHeld)}");

        var actaDate = request.ActaDate ?? DateOnly.FromDateTime(DateTime.Today);
        var (number, sequence) = await ResolveNumberAsync(company, ActaType.Delivery, request.Legacy, ct);
        var handedOverAt = MomentOf(actaDate);

        var acta = new Acta
        {
            CompanyId = companyId,
            Type = ActaType.Delivery,
            Number = number,
            Sequence = sequence,
            IsLegacy = request.Legacy is not null,
            City = request.City ?? company.City,
            ActaDate = actaDate,
            EmitterName = request.EmitterName ?? company.ItDepartmentName,
            EmitterPosition = request.EmitterPosition ?? "Departamento de TI",
            ReceiverName = party.Name,
            ReceiverPosition = party.Position,
            ReceiverEmployeeId = party.SignerId,
            LocationId = party.Location?.Id,
            LocationName = party.Location?.Name,
            ReplacesActaId = request.ReplacesActaId,
            Observations = request.Observations,
            DeclarationText = company.DeliveryDeclaration,
            Title = company.DeliveryTitle,
            Status = request.IssueImmediately ? ActaStatus.Issued : ActaStatus.Draft,
            IssuedAt = request.IssueImmediately ? handedOverAt : null
        };

        db.Actas.Add(acta);

        var line = 1;
        foreach (var asset in assets)
        {
            var assignment = new AssetAssignment
            {
                CompanyId = companyId,
                AssetId = asset.Id,
                EmployeeId = party.Employee?.Id,
                LocationId = party.Location?.Id,
                ResponsibleEmployeeId = party.Location is null ? null : party.SignerId,
                // La tenencia empieza cuando se entregó el equipo, no cuando se registró en el sistema.
                AssignedAt = handedOverAt,
                ExpectedReturnAt = request.ExpectedReturnAt,
                ConditionOnDelivery = asset.Condition,
                Status = AssignmentStatus.Active,
                DeliveryActaId = acta.Id
            };
            db.AssetAssignments.Add(assignment);

            asset.Status = party.Location is null ? AssetStatus.Assigned : AssetStatus.InService;
            asset.CurrentAssignmentId = assignment.Id;
            // Un equipo en servicio está, por definición, en esa ubicación: la ficha lo refleja sin que nadie lo teclee.
            if (party.Location is not null) asset.LocationId = party.Location.Id;

            acta.Items.Add(new ActaItem
            {
                ActaId = acta.Id,
                AssetId = asset.Id,
                AssignmentId = assignment.Id,
                LineNumber = line++,
                EmitterLabel = acta.EmitterName,
                ReceiverLabel = party.Name,
                AssetType = asset.Category.Name,
                Characteristics = BuildCharacteristics(asset),
                Storage = asset.Storage,
                SerialNumber = asset.SerialNumber,
                Condition = Describe(asset.Condition),
                AssetTag = asset.AssetTag
            });

            db.AssetEvents.Add(new AssetEvent
            {
                CompanyId = companyId,
                AssetId = asset.Id,
                Type = party.Location is null ? AssetEventType.Assigned : AssetEventType.PlacedInService,
                Description = party.Location is null
                    ? $"Asignado a {party.Name} mediante acta {number}"
                    : $"En servicio en {party.Location.Name}, bajo responsabilidad de {party.Name}, mediante acta {number}",
                EmployeeId = party.SignerId,
                ActaId = acta.Id,
                OccurredAt = handedOverAt,
                PerformedBy = currentUser.FullName
            });
        }

        await db.SaveChangesAsync(ct);
        await GeneratePdfAsync(acta, company, ct);
        await db.SaveChangesAsync(ct);

        await webhooks.EnqueueAsync(companyId, WebhookEventType.ActaIssued, ToPayload(acta), ct);
        await webhooks.EnqueueAsync(companyId, WebhookEventType.AssetAssigned, new
        {
            actaNumber = acta.Number,
            // "employee" se mantiene con el nombre de quien firma —el responsable, si es de área—
            // para no romper a quien ya consume este webhook; "location" es el dato nuevo.
            employee = party.Name,
            location = party.Location?.Name,
            assets = assets.Select(a => new { a.AssetTag, a.Name, a.SerialNumber })
        }, ct);
        await db.SaveChangesAsync(ct);

        return acta;
    }

    public async Task<Acta> CreateReturnAsync(Guid companyId, ReturnActaRequest request, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new InvalidOperationException("El acta de devolución debe incluir al menos un equipo.");

        var company = await GetCompanyAsync(companyId, ct);
        var party = await ResolvePartyAsync(request.EmployeeId, request.LocationId, ct);
        await EnsureReplaceableAsync(request.ReplacesActaId, ct);

        var assignmentIds = request.Lines.Select(l => l.AssignmentId).ToList();
        var query = db.AssetAssignments
            .Include(a => a.Asset).ThenInclude(a => a.Category)
            .Where(a => assignmentIds.Contains(a.Id));

        query = party.Location is null
            ? query.Where(a => a.EmployeeId == party.Employee!.Id)
            : query.Where(a => a.LocationId == party.Location.Id);

        var assignments = await query.ToListAsync(ct);

        if (assignments.Count != request.Lines.Count)
            throw new InvalidOperationException(party.Location is null
                ? "Una o más tenencias no existen o no pertenecen a este empleado."
                : "Una o más tenencias no existen o no pertenecen a esta ubicación.");

        var closed = assignments.Where(a => a.Status != AssignmentStatus.Active).Select(a => a.Asset.AssetTag).ToList();
        if (closed.Count > 0)
            throw new InvalidOperationException($"Estas asignaciones ya fueron cerradas: {string.Join(", ", closed)}");

        var actaDate = request.ActaDate ?? DateOnly.FromDateTime(DateTime.Today);
        var (number, sequence) = await ResolveNumberAsync(company, ActaType.Return, request.Legacy, ct);
        var returnedAt = MomentOf(actaDate);

        var acta = new Acta
        {
            CompanyId = companyId,
            Type = ActaType.Return,
            Number = number,
            Sequence = sequence,
            IsLegacy = request.Legacy is not null,
            City = request.City ?? company.City,
            ActaDate = actaDate,
            EmitterName = party.Name,
            EmitterPosition = party.Position,
            EmitterEmployeeId = party.SignerId,
            LocationId = party.Location?.Id,
            LocationName = party.Location?.Name,
            ReplacesActaId = request.ReplacesActaId,
            ReceiverName = request.ReceiverName ?? company.ItDepartmentName,
            ReceiverPosition = request.ReceiverPosition ?? "Departamento de TI",
            Observations = request.Observations,
            DeclarationText = company.ReturnDeclaration,
            Title = company.ReturnTitle,
            Status = request.IssueImmediately ? ActaStatus.Issued : ActaStatus.Draft,
            IssuedAt = request.IssueImmediately ? returnedAt : null
        };

        db.Actas.Add(acta);

        var line = 1;
        foreach (var input in request.Lines)
        {
            var assignment = assignments.First(a => a.Id == input.AssignmentId);
            var asset = assignment.Asset;

            assignment.Status = AssignmentStatus.Returned;
            assignment.ReturnedAt = returnedAt;
            assignment.ConditionOnReturn = input.ConditionOnReturn;
            assignment.ReturnActaId = acta.Id;
            assignment.ReturnNotes = input.Notes;

            asset.Condition = input.ConditionOnReturn;
            asset.Status = input.NewStatus;
            asset.CurrentAssignmentId = null;

            acta.Items.Add(new ActaItem
            {
                ActaId = acta.Id,
                AssetId = asset.Id,
                AssignmentId = assignment.Id,
                LineNumber = line++,
                EmitterLabel = party.Name,
                ReceiverLabel = acta.ReceiverName,
                AssetType = asset.Category.Name,
                Characteristics = BuildCharacteristics(asset),
                Storage = asset.Storage,
                SerialNumber = asset.SerialNumber,
                Condition = Describe(input.ConditionOnReturn),
                AssetTag = asset.AssetTag
            });

            db.AssetEvents.Add(new AssetEvent
            {
                CompanyId = companyId,
                AssetId = asset.Id,
                Type = party.Location is null ? AssetEventType.Returned : AssetEventType.RemovedFromService,
                Description = party.Location is null
                    ? $"Devuelto por {party.Name} mediante acta {number} en estado {Describe(input.ConditionOnReturn)}"
                    : $"Retirado de servicio en {party.Location.Name} mediante acta {number} en estado {Describe(input.ConditionOnReturn)}",
                EmployeeId = party.SignerId,
                ActaId = acta.Id,
                OccurredAt = returnedAt,
                PerformedBy = currentUser.FullName
            });
        }

        await db.SaveChangesAsync(ct);
        await GeneratePdfAsync(acta, company, ct);
        await db.SaveChangesAsync(ct);

        await webhooks.EnqueueAsync(companyId, WebhookEventType.ActaIssued, ToPayload(acta), ct);
        await webhooks.EnqueueAsync(companyId, WebhookEventType.AssetReturned, new
        {
            actaNumber = acta.Number,
            employee = party.Name,
            location = party.Location?.Name,
            assets = assignments.Select(a => new { a.Asset.AssetTag, a.Asset.Name, a.Asset.SerialNumber })
        }, ct);
        await db.SaveChangesAsync(ct);

        return acta;
    }

    public async Task<Acta> RegeneratePdfAsync(Guid actaId, CancellationToken ct = default)
    {
        var acta = await LoadActaAsync(actaId, ct);
        var company = await GetCompanyAsync(acta.CompanyId, ct);
        await GeneratePdfAsync(acta, company, ct);
        await db.SaveChangesAsync(ct);
        return acta;
    }

    public async Task<Acta> UpdateAsync(Guid actaId, UpdateActaRequest request, CancellationToken ct = default)
    {
        var acta = await LoadActaAsync(actaId, ct);
        EnsureEditable(acta);

        if (request.City is not null) acta.City = request.City.Trim();
        if (request.ActaDate is { } date) acta.ActaDate = date;
        if (request.EmitterName is not null) acta.EmitterName = request.EmitterName.Trim();
        if (request.ReceiverName is not null) acta.ReceiverName = request.ReceiverName.Trim();
        acta.EmitterPosition = Normalize(request.EmitterPosition, acta.EmitterPosition);
        acta.ReceiverPosition = Normalize(request.ReceiverPosition, acta.ReceiverPosition);
        acta.Observations = Normalize(request.Observations, acta.Observations);

        // Los nombres van dentro de la tabla de equipos, así que las líneas se reetiquetan.
        foreach (var item in acta.Items)
        {
            item.EmitterLabel = acta.Type == ActaType.Delivery ? acta.EmitterName : acta.EmitterName;
            item.ReceiverLabel = acta.ReceiverName;
        }

        DiscardSignatures(acta);
        await FinishEditAsync(acta, ct);
        return acta;
    }

    public async Task<Acta> SyncFromRecordsAsync(Guid actaId, CancellationToken ct = default)
    {
        var acta = await LoadActaAsync(actaId, ct);
        EnsureEditable(acta);

        var company = await GetCompanyAsync(acta.CompanyId, ct);

        // La contraparte del departamento de TI: quien recibe en una entrega, quien devuelve en una devolución.
        var counterpartId = acta.Type == ActaType.Delivery ? acta.ReceiverEmployeeId : acta.EmitterEmployeeId;
        if (counterpartId is { } employeeId)
        {
            var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId, ct);
            if (employee is not null)
            {
                if (acta.Type == ActaType.Delivery)
                {
                    acta.ReceiverName = employee.FullName;
                    acta.ReceiverPosition = employee.Position;
                    acta.EmitterName = company.ItDepartmentName;
                }
                else
                {
                    acta.EmitterName = employee.FullName;
                    acta.EmitterPosition = employee.Position;
                    acta.ReceiverName = company.ItDepartmentName;
                }
            }
        }

        // La ubicación puede haberse renombrado desde que se emitió; mientras el acta sea editable
        // vale la pena reflejarlo, igual que se refresca el cargo de la persona.
        if (acta.LocationId is { } locationId)
        {
            var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == locationId, ct);
            if (location is not null) acta.LocationName = location.Name;
        }

        var assetIds = acta.Items.Where(i => i.AssetId is not null).Select(i => i.AssetId!.Value).ToList();
        var assets = await db.Assets.Include(a => a.Category)
            .Where(a => assetIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        foreach (var item in acta.Items)
        {
            item.EmitterLabel = acta.EmitterName;
            item.ReceiverLabel = acta.ReceiverName;

            if (item.AssetId is not { } assetId || !assets.TryGetValue(assetId, out var asset)) continue;

            item.AssetType = asset.Category.Name;
            item.AssetTag = asset.AssetTag;
            item.Characteristics = BuildCharacteristics(asset);
            item.Storage = asset.Storage;
            item.SerialNumber = asset.SerialNumber;
        }

        DiscardSignatures(acta);
        await FinishEditAsync(acta, ct);
        return acta;
    }

    /// <summary>
    /// Un acta con el escaneo del papel firmado ya no se toca: lo que vale es ese documento.
    /// Para cambiarla hay que anularla y emitir una nueva.
    /// </summary>
    private static void EnsureEditable(Acta acta)
    {
        if (acta.Status == ActaStatus.Voided)
            throw new InvalidOperationException("El acta está anulada y no admite cambios.");

        if (acta.SignedScanPath is not null)
            throw new InvalidOperationException(
                "El acta ya tiene cargado el escaneo firmado en papel. Para corregirla, anúlela y emita una nueva.");
    }

    /// <summary>
    /// Al cambiar lo impreso se descartan las firmas: nadie debe quedar firmando un texto distinto
    /// del que vio. Habrá que volver a firmar el acta corregida.
    /// </summary>
    private static void DiscardSignatures(Acta acta)
    {
        acta.EmitterSignaturePath = null;
        acta.ReceiverSignaturePath = null;
        acta.EmitterSignedAt = null;
        acta.ReceiverSignedAt = null;
        if (acta.Status == ActaStatus.Signed) acta.Status = ActaStatus.Issued;
    }

    private async Task FinishEditAsync(Acta acta, CancellationToken ct)
    {
        var company = await GetCompanyAsync(acta.CompanyId, ct);
        await db.SaveChangesAsync(ct);
        await GeneratePdfAsync(acta, company, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Cadena vacía borra el campo; null lo deja como estaba.</summary>
    private static string? Normalize(string? incoming, string? current) =>
        incoming is null ? current : string.IsNullOrWhiteSpace(incoming) ? null : incoming.Trim();

    public async Task<Acta> SignAsync(Guid actaId, bool isEmitter, byte[] signaturePng, CancellationToken ct = default)
    {
        var acta = await LoadActaAsync(actaId, ct);
        if (acta.Status == ActaStatus.Voided)
            throw new InvalidOperationException("No se puede firmar un acta anulada.");

        var folder = Path.Combine("actas", acta.CompanyId.ToString(), "firmas");
        // Se recorta el lienzo vacío: una rúbrica muy apaisada se imprimiría minúscula en el acta.
        var trimmed = signatureProcessor.Normalize(signaturePng);
        var path = await storage.SaveBytesAsync(trimmed, folder, $"{acta.Number}_{(isEmitter ? "emisor" : "receptor")}.png", ct);

        if (isEmitter)
        {
            acta.EmitterSignaturePath = path;
            acta.EmitterSignedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            acta.ReceiverSignaturePath = path;
            acta.ReceiverSignedAt = DateTimeOffset.UtcNow;
        }

        if (acta.Status == ActaStatus.Draft) acta.Status = ActaStatus.Issued;
        if (acta is { EmitterSignedAt: not null, ReceiverSignedAt: not null }) acta.Status = ActaStatus.Signed;

        var company = await GetCompanyAsync(acta.CompanyId, ct);
        await GeneratePdfAsync(acta, company, ct);
        await db.SaveChangesAsync(ct);

        if (acta.Status == ActaStatus.Signed)
        {
            await webhooks.EnqueueAsync(acta.CompanyId, WebhookEventType.ActaSigned, ToPayload(acta), ct);
            await db.SaveChangesAsync(ct);
        }

        return acta;
    }

    public async Task<Acta> RemoveSignatureAsync(Guid actaId, bool isEmitter, CancellationToken ct = default)
    {
        var acta = await LoadActaAsync(actaId, ct);
        EnsureEditable(acta);

        var ruta = isEmitter ? acta.EmitterSignaturePath : acta.ReceiverSignaturePath;
        if (ruta is null)
            throw new InvalidOperationException(
                $"El acta no tiene firma {(isEmitter ? "del emisor" : "del receptor")}.");

        await storage.DeleteAsync(ruta, ct);

        if (isEmitter)
        {
            acta.EmitterSignaturePath = null;
            acta.EmitterSignedAt = null;
        }
        else
        {
            acta.ReceiverSignaturePath = null;
            acta.ReceiverSignedAt = null;
        }

        // Ya no está firmada por ambas partes, así que vuelve a estar sólo emitida.
        if (acta.Status == ActaStatus.Signed) acta.Status = ActaStatus.Issued;

        var company = await GetCompanyAsync(acta.CompanyId, ct);
        await db.SaveChangesAsync(ct);
        await GeneratePdfAsync(acta, company, ct);
        await db.SaveChangesAsync(ct);

        return acta;
    }

    public async Task<Acta> AttachSignedScanAsync(Guid actaId, Stream content, string fileName, CancellationToken ct = default)
    {
        var acta = await LoadActaAsync(actaId, ct);
        var folder = Path.Combine("actas", acta.CompanyId.ToString(), "escaneos");
        acta.SignedScanPath = await storage.SaveAsync(content, folder, fileName, ct);
        acta.Status = ActaStatus.Signed;

        await db.SaveChangesAsync(ct);
        await webhooks.EnqueueAsync(acta.CompanyId, WebhookEventType.ActaSigned, ToPayload(acta), ct);
        await db.SaveChangesAsync(ct);
        return acta;
    }

    /// <summary>Anula el acta y revierte su efecto: las entregas liberan el equipo, las devoluciones reabren la asignación.</summary>
    public async Task<Acta> VoidAsync(Guid actaId, string reason, CancellationToken ct = default)
    {
        var acta = await LoadActaAsync(actaId, ct);
        if (acta.Status == ActaStatus.Voided) return acta;

        var itemAssignmentIds = acta.Items.Where(i => i.AssignmentId is not null).Select(i => i.AssignmentId!.Value).ToList();
        var assignments = await db.AssetAssignments
            .Include(a => a.Asset)
            .Where(a => itemAssignmentIds.Contains(a.Id))
            .ToListAsync(ct);

        foreach (var assignment in assignments)
        {
            if (acta.Type == ActaType.Delivery)
            {
                assignment.Status = AssignmentStatus.Cancelled;
                assignment.Asset.Status = AssetStatus.Available;
                assignment.Asset.CurrentAssignmentId = null;
            }
            else
            {
                assignment.Status = AssignmentStatus.Active;
                assignment.ReturnedAt = null;
                assignment.ConditionOnReturn = null;
                assignment.ReturnActaId = null;
                // Reabrir la tenencia la devuelve al estado que tenía: asignada si era de una
                // persona, en servicio si era de un área.
                assignment.Asset.Status = assignment.LocationId is null ? AssetStatus.Assigned : AssetStatus.InService;
                assignment.Asset.CurrentAssignmentId = assignment.Id;
            }

            db.AssetEvents.Add(new AssetEvent
            {
                CompanyId = acta.CompanyId,
                AssetId = assignment.AssetId,
                Type = AssetEventType.StatusChanged,
                Description = $"Acta {acta.Number} anulada: {reason}",
                ActaId = acta.Id,
                PerformedBy = currentUser.FullName
            });
        }

        acta.Status = ActaStatus.Voided;
        acta.VoidReason = reason;
        await db.SaveChangesAsync(ct);
        return acta;
    }

    /// <summary>
    /// La contraparte del departamento de TI en el acta: la persona que se lleva el equipo, o el
    /// responsable que firma por una ubicación. Guarda ambos vínculos porque el acta necesita un
    /// nombre y un cargo, y la tenencia necesita saber a cuál de los dos custodios apuntar.
    /// </summary>
    private sealed record CustodyParty(Employee? Employee, Location? Location, string Name, string? Position, Guid SignerId);

    /// <summary>
    /// Resuelve a quién se entrega o quién devuelve. Un acta es alguien firmando, así que una
    /// ubicación sin responsable no puede tener acta: se le asigna uno, o los equipos se ponen en
    /// servicio sin acta, que para eso existe esa vía.
    /// </summary>
    private async Task<CustodyParty> ResolvePartyAsync(Guid? employeeId, Guid? locationId, CancellationToken ct)
    {
        if (employeeId is not null && locationId is not null)
            throw new InvalidOperationException("Indique una persona o una ubicación, no ambas.");

        if (locationId is { } placeId)
        {
            var location = await db.Locations
                .Include(l => l.ResponsibleEmployee)
                .FirstOrDefaultAsync(l => l.Id == placeId, ct)
                ?? throw new InvalidOperationException("La ubicación no existe en esta empresa.");

            var responsible = location.ResponsibleEmployee
                ?? throw new InvalidOperationException(
                    $"«{location.Name}» no tiene responsable asignado y el acta necesita quién la firme. " +
                    "Asígnele un responsable, o ponga los equipos en servicio sin acta.");

            return new CustodyParty(null, location, responsible.FullName, responsible.Position, responsible.Id);
        }

        if (employeeId is not { } personId)
            throw new InvalidOperationException("Indique la persona o la ubicación del acta.");

        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == personId, ct)
            ?? throw new InvalidOperationException("El empleado no existe en esta empresa.");

        return new CustodyParty(employee, null, employee.FullName, employee.Position, employee.Id);
    }

    /// <summary>
    /// Sólo se reemplaza un acta anulada. Si la anterior sigue viva quedarían dos documentos
    /// vigentes diciendo lo mismo, que es peor que el error que se quería corregir.
    /// </summary>
    private async Task EnsureReplaceableAsync(Guid? replacesActaId, CancellationToken ct)
    {
        if (replacesActaId is not { } id) return;

        var anterior = await db.Actas.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new { a.Number, a.Status })
            .FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("El acta que se pretende reemplazar no existe en esta empresa.");

        if (anterior.Status != ActaStatus.Voided)
            throw new InvalidOperationException(
                $"El acta {anterior.Number} no está anulada; anúlela antes de emitir la que la reemplaza.");

        var yaReemplazada = await db.Actas.AsNoTracking()
            .Where(a => a.ReplacesActaId == id)
            .Select(a => a.Number)
            .FirstOrDefaultAsync(ct);

        if (yaReemplazada is not null)
            throw new InvalidOperationException(
                $"El acta {anterior.Number} ya fue reemplazada por {yaReemplazada}.");
    }

    /// <summary>Un equipo bajo custodia no se puede volver a entregar: da igual si lo tiene una persona o un área.</summary>
    internal static bool IsHeld(AssetStatus status) =>
        status is AssetStatus.Assigned or AssetStatus.InService;

    private async Task GeneratePdfAsync(Acta acta, Company company, CancellationToken ct)
    {
        var logo = await ReadOptionalAsync(company.LogoPath, ct);
        var emitterSignature = await ReadOptionalAsync(acta.EmitterSignaturePath, ct);
        var receiverSignature = await ReadOptionalAsync(acta.ReceiverSignaturePath, ct);

        var bytes = pdfGenerator.Render(acta, company, logo, emitterSignature, receiverSignature);
        var folder = Path.Combine("actas", company.Id.ToString(), acta.ActaDate.Year.ToString());

        if (acta.PdfPath is not null) await storage.DeleteAsync(acta.PdfPath, ct);
        acta.PdfPath = await storage.SaveBytesAsync(bytes, folder, $"{acta.Number}.pdf", ct);
    }

    private async Task<byte[]?> ReadOptionalAsync(string? relativePath, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return null;

        await using var stream = await storage.TryOpenReadAsync(relativePath, ct);
        if (stream is null) return null;

        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory, ct);
        return memory.ToArray();
    }

    private async Task<Acta> LoadActaAsync(Guid actaId, CancellationToken ct) =>
        await db.Actas.Include(a => a.Items).FirstOrDefaultAsync(a => a.Id == actaId, ct)
            ?? throw new InvalidOperationException("Acta no encontrada.");

    /// <summary>
    /// Decide el número del acta. Sin datos históricos consume el correlativo automático; con ellos
    /// respeta el número impreso en el papel, verifica que no exista ya y sube el correlativo para
    /// que la numeración automática continúe después del histórico cargado.
    /// </summary>
    private async Task<(string Number, int Sequence)> ResolveNumberAsync(
        Company company, ActaType type, LegacyActaInfo? legacy, CancellationToken ct)
    {
        if (legacy is null) return await sequences.NextActaNumberAsync(company, type, ct);

        var prefix = type == ActaType.Delivery ? company.ActaDeliveryPrefix : company.ActaReturnPrefix;
        var explicitNumber = legacy.Number?.Trim().ToUpperInvariant();

        // El correlativo indicado manda; si no, se intenta leer del número sólo cuando éste sigue
        // el formato de la empresa. Un número con formato propio se respeta tal cual pero queda
        // fuera de la serie automática: mezclarlo movería el contador a un valor sin sentido.
        var sequence = legacy.Sequence ?? SequenceFromFormattedNumber(explicitNumber, prefix);

        if (sequence is null && string.IsNullOrWhiteSpace(explicitNumber))
            throw new InvalidOperationException(
                $"Indique el correlativo del acta histórica, o un número con el formato {prefix}-000-001.");

        if (sequence is { } value && (value < 1 || value > 999_999))
            throw new InvalidOperationException("El correlativo debe estar entre 1 y 999999.");

        var number = explicitNumber ?? NumberSequenceService.BuildActaNumber(company, type, sequence!.Value);

        var taken = await db.Actas.IgnoreQueryFilters()
            .AnyAsync(a => a.CompanyId == company.Id && a.Number == number, ct);
        if (taken)
            throw new InvalidOperationException($"Ya existe un acta con el número {number} en esta empresa.");

        // Sólo se adelanta el contador cuando el acta pertenece a la serie de la empresa.
        if (sequence is { } inSeries)
            await sequences.EnsureAtLeastAsync(company.Id, INumberSequenceService.ActaScope(type), inSeries, ct);

        return (number, sequence ?? 0);
    }

    /// <summary>
    /// Lee el correlativo de un número que sigue el formato de la empresa: con prefijo ACT-IC,
    /// "ACT-IC-000-047" devuelve 47. Un número con cualquier otro formato devuelve null, porque
    /// no forma parte de la serie automática.
    /// </summary>
    private static int? SequenceFromFormattedNumber(string? number, string prefix)
    {
        if (string.IsNullOrWhiteSpace(number)) return null;

        var expected = $"{prefix.ToUpperInvariant()}-";
        if (!number.StartsWith(expected, StringComparison.Ordinal)) return null;

        var tail = number[expected.Length..].Replace("-", string.Empty);
        return tail.Length == 6 && int.TryParse(tail, out var value) ? value : null;
    }

    /// <summary>
    /// Instante que se registra para la entrega o devolución. Si el acta es de hoy se usa la hora
    /// real; si es de una fecha pasada —una carga histórica— se ancla al mediodía de ese día, que
    /// evita que el cambio de huso mueva el registro al día anterior.
    /// </summary>
    private static DateTimeOffset MomentOf(DateOnly actaDate) =>
        actaDate == DateOnly.FromDateTime(DateTime.UtcNow.Date)
            ? DateTimeOffset.UtcNow
            : new DateTimeOffset(actaDate.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);

    private async Task<Company> GetCompanyAsync(Guid companyId, CancellationToken ct) =>
        await db.Companies.FirstOrDefaultAsync(c => c.Id == companyId, ct)
            ?? throw new InvalidOperationException("Empresa no encontrada.");

    private static object ToPayload(Acta acta) => new
    {
        actaId = acta.Id,
        number = acta.Number,
        type = acta.Type.ToString(),
        status = acta.Status.ToString(),
        emitter = acta.EmitterName,
        receiver = acta.ReceiverName,
        date = acta.ActaDate.ToString("yyyy-MM-dd"),
        items = acta.Items.Count
    };

    /// <summary>Arma la columna CARACTERÍSTICAS con lo que haya: marca, modelo y detalle técnico.</summary>
    private static string BuildCharacteristics(Asset asset)
    {
        var parts = new[] { asset.Brand, asset.Model, asset.Characteristics }
            .Where(p => !string.IsNullOrWhiteSpace(p));
        var text = string.Join(" ", parts).Trim();
        return text.Length == 0 ? asset.Name : text;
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
