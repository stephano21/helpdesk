using System.Text.Json;
using Helpdesk.Api.Auth;
using Helpdesk.Api.Common;
using Helpdesk.Api.Contracts;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

public static class ActaEndpoints
{
    /// <summary>El detalle de auditoría se guarda en camelCase, igual que el resto de la API.</summary>
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public static void MapActaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/actas").WithTags("Actas").RequireAuthorization(Policies.Technician);

        group.MapGet("/", ListAsync);
        group.MapGet("/summary", GetSummaryAsync);
        group.MapGet("/export", ExportAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapGet("/{id:guid}/pdf", DownloadPdfAsync);
        group.MapGet("/{id:guid}/scan", DownloadScanAsync);
        group.MapPost("/delivery", CreateDeliveryAsync);
        group.MapPost("/return", CreateReturnAsync);
        group.MapPost("/{id:guid}/sign", SignAsync);
        group.MapDelete("/{id:guid}/sign", RemoveSignatureAsync);
        group.MapPost("/{id:guid}/scan", UploadScanAsync).DisableAntiforgery();
        group.MapPut("/{id:guid}", UpdateActaAsync);
        group.MapPost("/{id:guid}/sync", SyncAsync);
        group.MapPost("/{id:guid}/regenerate", RegenerateAsync);
        group.MapPost("/{id:guid}/void", VoidAsync).RequireAuthorization(Policies.CompanyAdmin);
    }

    private static async Task<IResult> ListAsync(
        HelpdeskDbContext db, ActaType? type, ActaStatus? status, string? search,
        Guid? employeeId, Guid? locationId, bool? legacy, int? page, int? pageSize, CancellationToken ct)
    {
        var (currentPage, size) = Paging.Normalize(page, pageSize);
        var query = Filter(db, type, status, search, employeeId, locationId, legacy);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.ActaDate).ThenByDescending(a => a.Sequence)
            .Skip((currentPage - 1) * size)
            .Take(size)
            .Select(a => new ActaListItem(
                a.Id, a.Number, a.Type, a.Status, a.ActaDate, a.EmitterName, a.ReceiverName,
                a.Items.Count, a.SignedScanPath != null, a.IsLegacy, a.LocationName))
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<ActaListItem>(items, total, currentPage, size));
    }

    /// <summary>Filtros del listado, compartidos por el listado, el resumen y la exportación.</summary>
    private static IQueryable<Acta> Filter(
        HelpdeskDbContext db, ActaType? type, ActaStatus? status, string? search,
        Guid? employeeId, Guid? locationId, bool? legacy)
    {
        var query = db.Actas.AsNoTracking();

        if (legacy is { } onlyLegacy) query = query.Where(a => a.IsLegacy == onlyLegacy);
        if (type is { } actaType) query = query.Where(a => a.Type == actaType);
        if (status is { } actaStatus) query = query.Where(a => a.Status == actaStatus);
        if (employeeId is { } employee)
            query = query.Where(a => a.EmitterEmployeeId == employee || a.ReceiverEmployeeId == employee);

        if (locationId is { } place) query = query.Where(a => a.LocationId == place);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(a =>
                EF.Functions.ILike(a.Number, term) ||
                EF.Functions.ILike(a.EmitterName, term) ||
                EF.Functions.ILike(a.ReceiverName, term));
        }

        return query;
    }

    private static async Task<IResult> GetSummaryAsync(
        HelpdeskDbContext db, ActaType? type, ActaStatus? status, string? search,
        Guid? employeeId, Guid? locationId, bool? legacy, CancellationToken ct)
    {
        var query = Filter(db, type, status, search, employeeId, locationId, legacy);

        var summary = await query
            .GroupBy(a => 1)
            .Select(g => new ActaListSummary(
                g.Count(),
                g.Count(a => a.Type == ActaType.Delivery),
                g.Count(a => a.Type == ActaType.Return),
                g.Count(a => a.Status == ActaStatus.Signed),
                // Emitida o borrador: lo que todavía espera firma de alguien.
                g.Count(a => a.Status == ActaStatus.Issued || a.Status == ActaStatus.Draft),
                g.Count(a => a.Status == ActaStatus.Voided)))
            .FirstOrDefaultAsync(ct);

        return TypedResults.Ok(summary ?? new ActaListSummary(0, 0, 0, 0, 0, 0));
    }

    private static async Task<IResult> ExportAsync(
        HelpdeskDbContext db, IExcelExporter excel, ITenantContext tenant,
        ActaType? type, ActaStatus? status, string? search, Guid? employeeId, Guid? locationId,
        bool? legacy, CancellationToken ct)
    {
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == tenant.CompanyId, ct);
        if (company is null) return TypedResults.Problem("Empresa no encontrada.", statusCode: 400);

        var rows = await Filter(db, type, status, search, employeeId, locationId, legacy)
            .OrderByDescending(a => a.ActaDate).ThenByDescending(a => a.Sequence)
            .Take(Paging.MaxExportRows + 1)
            .Select(a => new
            {
                a.Number, a.Type, a.Status, a.ActaDate, a.EmitterName, a.EmitterPosition,
                a.ReceiverName, a.ReceiverPosition, a.LocationName,
                Equipos = a.Items.Count, a.IsLegacy,
                Escaneo = a.SignedScanPath != null, a.EmitterSignedAt, a.ReceiverSignedAt, a.Observations
            })
            .ToListAsync(ct);

        var truncated = rows.Count > Paging.MaxExportRows;
        if (truncated) rows.RemoveAt(rows.Count - 1);

        var filters = new List<ExcelFilter>();
        if (!string.IsNullOrWhiteSpace(search)) filters.Add(new ExcelFilter("Búsqueda", search.Trim()));
        if (type is { } t) filters.Add(new ExcelFilter("Tipo", t == ActaType.Delivery ? "Entrega" : "Devolución"));
        if (status is { } st) filters.Add(new ExcelFilter("Estado", Describe(st)));
        if (legacy is { } lg) filters.Add(new ExcelFilter("Históricas", lg ? "Sólo históricas" : "Sin históricas"));
        if (employeeId is { } e)
            filters.Add(new ExcelFilter("Persona", await AssetEndpoints.NameOfAsync(
                db.Employees.Where(x => x.Id == e).Select(x => x.FullName), ct)));
        if (locationId is { } l)
            filters.Add(new ExcelFilter("Ubicación", await AssetEndpoints.NameOfAsync(
                db.Locations.Where(x => x.Id == l).Select(x => x.Name), ct)));

        var bytes = excel.Build(new ExcelReport(
            SheetName: "Actas",
            Title: "Actas de entrega y devolución",
            Company: company.Name,
            Columns:
            [
                new ExcelColumn("Número"), new ExcelColumn("Tipo"), new ExcelColumn("Estado"),
                new ExcelColumn("Fecha", ExcelFormat.Date),
                new ExcelColumn("Emisor"), new ExcelColumn("Cargo del emisor"),
                new ExcelColumn("Receptor"), new ExcelColumn("Cargo del receptor"),
                new ExcelColumn("Ubicación"), new ExcelColumn("Equipos", ExcelFormat.Number),
                new ExcelColumn("Histórica"), new ExcelColumn("Escaneo firmado"),
                new ExcelColumn("Firmó emisor", ExcelFormat.DateTime),
                new ExcelColumn("Firmó receptor", ExcelFormat.DateTime),
                new ExcelColumn("Observaciones")
            ],
            Rows: [.. rows.Select(r => new object?[]
            {
                r.Number, r.Type == ActaType.Delivery ? "Entrega" : "Devolución", Describe(r.Status),
                r.ActaDate, r.EmitterName, r.EmitterPosition, r.ReceiverName, r.ReceiverPosition,
                r.LocationName, r.Equipos, r.IsLegacy ? "Sí" : "No", r.Escaneo ? "Sí" : "No",
                r.EmitterSignedAt, r.ReceiverSignedAt, r.Observations
            })],
            Filters: filters,
            Truncated: truncated));

        return TypedResults.File(bytes, ExcelFileName.ContentType, ExcelFileName.For("actas", company));
    }

    private static string Describe(ActaStatus status) => status switch
    {
        ActaStatus.Draft => "Borrador",
        ActaStatus.Issued => "Emitida",
        ActaStatus.Signed => "Firmada",
        ActaStatus.Voided => "Anulada",
        _ => status.ToString()
    };

    private static async Task<IResult> GetAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var acta = await db.Actas.AsNoTracking()
            .Include(a => a.Items)
            .Include(a => a.ReplacesActa)
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (acta is null) return TypedResults.NotFound();

        // El sentido contrario del vínculo no se guarda, se consulta: así los dos lados no pueden
        // contradecirse.
        var reemplazada = await db.Actas.AsNoTracking()
            .Where(a => a.ReplacesActaId == id)
            .Select(a => new { a.Id, a.Number })
            .FirstOrDefaultAsync(ct);

        return TypedResults.Ok(new ActaDto(
            acta.Id, acta.Number, acta.Type, acta.Status, acta.City, acta.ActaDate,
            acta.EmitterName, acta.EmitterPosition, acta.ReceiverName, acta.ReceiverPosition,
            acta.Observations, acta.DeclarationText, acta.Title,
            acta.LocationId, acta.LocationName,
            acta.EmitterEmployeeId, acta.ReceiverEmployeeId,
            acta.ReplacesActaId, acta.ReplacesActa?.Number,
            reemplazada?.Id, reemplazada?.Number,
            acta.IssuedAt, acta.EmitterSignedAt, acta.ReceiverSignedAt,
            acta.PdfPath is not null, acta.SignedScanPath is not null, acta.IsLegacy, acta.VoidReason,
            acta.Items.OrderBy(i => i.LineNumber).Select(i => new ActaItemDto(
                i.LineNumber, i.AssetId, i.AssetTag, i.EmitterLabel, i.ReceiverLabel, i.AssetType,
                i.Characteristics, i.Storage, i.SerialNumber, i.Condition, i.Quantity,
                i.AssignmentId)).ToList()));
    }

    private static async Task<IResult> DownloadPdfAsync(Guid id, HelpdeskDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var acta = await db.Actas.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (acta?.PdfPath is null) return TypedResults.NotFound();

        var stream = await storage.TryOpenReadAsync(acta.PdfPath, ct);
        return stream is null
            ? TypedResults.NotFound()
            : TypedResults.File(stream, "application/pdf", $"{acta.Number}.pdf");
    }

    private static async Task<IResult> DownloadScanAsync(Guid id, HelpdeskDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var acta = await db.Actas.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (acta?.SignedScanPath is null) return TypedResults.NotFound();

        var stream = await storage.TryOpenReadAsync(acta.SignedScanPath, ct);
        if (stream is null) return TypedResults.NotFound();

        var extension = Path.GetExtension(acta.SignedScanPath).ToLowerInvariant();
        var contentType = extension switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };

        return TypedResults.File(stream, contentType, $"{acta.Number}-firmada{extension}");
    }

    private static async Task<IResult> CreateDeliveryAsync(
        CreateDeliveryActaRequest request, HttpContext http, HelpdeskDbContext db,
        IActaService actas, IFileStorage storage, CancellationToken ct)
    {
        var acta = await actas.CreateDeliveryAsync(http.User.CompanyId(), new DeliveryActaRequest(
            request.EmployeeId, request.AssetIds, request.ActaDate, request.City, request.Observations,
            request.EmitterName, request.EmitterPosition, request.ExpectedReturnAt,
            IssueImmediately: true,
            Legacy: ToLegacy(request.Legacy),
            LocationId: request.LocationId,
            ReplacesActaId: request.ReplacesActaId), ct);

        // Firmar como emisor en el mismo paso ahorra abrir el acta sólo para estampar la rúbrica de TI.
        if (request.EmitterSignatureId is { } signatureId)
            await ApplySavedSignatureAsync(db, actas, storage, acta.Id, isEmitter: true, signatureId, ct);

        return TypedResults.Created($"/api/actas/{acta.Id}", new { acta.Id, acta.Number });
    }

    internal static async Task ApplySavedSignatureAsync(
        HelpdeskDbContext db, IActaService actas, IFileStorage storage,
        Guid actaId, bool isEmitter, Guid signatureId, CancellationToken ct)
    {
        var saved = await db.SavedSignatures.FirstOrDefaultAsync(s => s.Id == signatureId && s.IsActive, ct);
        if (saved is null) return;

        var png = await ReadAllAsync(storage, saved.ImagePath, ct);
        if (png is null) return;
        saved.TimesUsed++;
        saved.LastUsedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        await actas.SignAsync(actaId, isEmitter, png, ct);
    }

    private static async Task<IResult> CreateReturnAsync(
        CreateReturnActaRequest request, HttpContext http, HelpdeskDbContext db,
        IActaService actas, IFileStorage storage, CancellationToken ct)
    {
        var lines = request.Lines
            .Select(l => new ReturnActaLine(l.AssignmentId, l.ConditionOnReturn, l.NewStatus, l.Notes))
            .ToList();

        var acta = await actas.CreateReturnAsync(http.User.CompanyId(), new ReturnActaRequest(
            request.EmployeeId, lines, request.ActaDate, request.City, request.Observations,
            request.ReceiverName, request.ReceiverPosition,
            IssueImmediately: true,
            Legacy: ToLegacy(request.Legacy),
            LocationId: request.LocationId,
            ReplacesActaId: request.ReplacesActaId), ct);

        // En una devolución TI es el receptor, así que su firma va del lado del receptor.
        if (request.ReceiverSignatureId is { } signatureId)
            await ApplySavedSignatureAsync(db, actas, storage, acta.Id, isEmitter: false, signatureId, ct);

        return TypedResults.Created($"/api/actas/{acta.Id}", new { acta.Id, acta.Number });
    }

    /// <summary>
    /// Firma el acta, ya sea con una rúbrica dibujada en el momento o con una de las firmas
    /// guardadas del departamento de TI.
    /// </summary>
    private static async Task<IResult> SignAsync(
        Guid id, SignActaRequest request, HelpdeskDbContext db,
        IActaService actas, IFileStorage storage, CancellationToken ct)
    {
        byte[] png;

        if (request.SavedSignatureId is { } savedId)
        {
            var saved = await db.SavedSignatures.FirstOrDefaultAsync(s => s.Id == savedId && s.IsActive, ct);
            var bytes = saved is null ? null : await ReadAllAsync(storage, saved.ImagePath, ct);
            if (saved is null || bytes is null)
                return TypedResults.Problem("La firma guardada no existe o su archivo no está disponible.", statusCode: 400);

            png = bytes;
            saved.TimesUsed++;
            saved.LastUsedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        else if (!SignatureEndpoints.TryDecodePng(request.SignaturePngBase64, out png, out var error))
        {
            return TypedResults.Problem(error, statusCode: 400);
        }

        var acta = await actas.SignAsync(id, request.IsEmitter, png, ct);
        return TypedResults.Ok(new { acta.Id, acta.Number, status = acta.Status.ToString() });
    }

    private static LegacyActaInfo? ToLegacy(LegacyActaRequest? request) =>
        request is null ? null : new LegacyActaInfo(request.Number, request.Sequence);

    /// <summary>Quita la firma de una parte y regenera el PDF; la otra firma se conserva.</summary>
    private static async Task<IResult> RemoveSignatureAsync(
        Guid id, bool isEmitter, HelpdeskDbContext db, IActaService actas,
        ICurrentUser currentUser, CancellationToken ct)
    {
        var acta = await actas.RemoveSignatureAsync(id, isEmitter, ct);

        db.AuditLogs.Add(new AuditLog
        {
            CompanyId = acta.CompanyId,
            UserId = currentUser.UserId,
            UserName = currentUser.FullName,
            Action = "acta.signature.remove",
            EntityType = nameof(Acta),
            EntityId = acta.Id,
            Data = JsonSerializer.Serialize(
                new { acta.Number, parte = isEmitter ? "emisor" : "receptor" }, AuditJson),
            IpAddress = currentUser.IpAddress,
        });
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(new { acta.Id, acta.Number, status = acta.Status.ToString() });
    }

    private static async Task<byte[]?> ReadAllAsync(IFileStorage storage, string path, CancellationToken ct)
    {
        await using var stream = await storage.TryOpenReadAsync(path, ct);
        if (stream is null) return null;

        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory, ct);
        return memory.ToArray();
    }

    /// <summary>Carga del acta firmada a mano y escaneada; es la evidencia definitiva.</summary>
    private static async Task<IResult> UploadScanAsync(Guid id, IFormFile file, IActaService actas, CancellationToken ct)
    {
        if (file.Length == 0) return TypedResults.Problem("El archivo está vacío.", statusCode: 400);
        if (file.Length > 25 * 1024 * 1024) return TypedResults.Problem("El archivo supera los 25 MB.", statusCode: 400);

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".pdf" or ".png" or ".jpg" or ".jpeg"))
            return TypedResults.Problem("Sólo se aceptan archivos PDF, PNG o JPG.", statusCode: 400);

        await using var stream = file.OpenReadStream();
        var acta = await actas.AttachSignedScanAsync(id, stream, file.FileName, ct);
        return TypedResults.Ok(new { acta.Id, acta.Number, status = acta.Status.ToString() });
    }

    /// <summary>Corrige los datos impresos de un acta emitida y regenera su PDF.</summary>
    private static async Task<IResult> UpdateActaAsync(
        Guid id, EditActaRequest request, IActaService actas, CancellationToken ct)
    {
        var acta = await actas.UpdateAsync(id, new UpdateActaRequest(
            request.City, request.ActaDate, request.EmitterName, request.EmitterPosition,
            request.ReceiverName, request.ReceiverPosition, request.Observations), ct);

        return TypedResults.Ok(new { acta.Id, acta.Number, status = acta.Status.ToString() });
    }

    /// <summary>Vuelve a copiar al acta el nombre, el cargo y los datos de los equipos tal como están hoy.</summary>
    private static async Task<IResult> SyncAsync(Guid id, IActaService actas, CancellationToken ct)
    {
        var acta = await actas.SyncFromRecordsAsync(id, ct);
        return TypedResults.Ok(new { acta.Id, acta.Number, status = acta.Status.ToString() });
    }

    private static async Task<IResult> RegenerateAsync(Guid id, IActaService actas, CancellationToken ct)
    {
        var acta = await actas.RegeneratePdfAsync(id, ct);
        return TypedResults.Ok(new { acta.Id, acta.Number });
    }

    private static async Task<IResult> VoidAsync(Guid id, VoidActaRequest request, IActaService actas, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return TypedResults.Problem("Indique el motivo de la anulación.", statusCode: 400);

        var acta = await actas.VoidAsync(id, request.Reason.Trim(), ct);
        return TypedResults.Ok(new { acta.Id, acta.Number, status = acta.Status.ToString() });
    }
}
