using System.Linq.Expressions;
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

public static class AssetEndpoints
{
    public static void MapAssetEndpoints(this IEndpointRouteBuilder app)
    {
        var categories = app.MapGroup("/api/asset-categories").WithTags("Catálogos").RequireAuthorization(Policies.Member);
        categories.MapGet("/", ListCategoriesAsync);
        // El catálogo es del grupo, así que administrarlo requiere ser administrador de una empresa.
        categories.MapPost("/", CreateCategoryAsync).RequireAuthorization(Policies.CompanyAdmin);
        categories.MapPut("/{id:guid}", UpdateCategoryAsync).RequireAuthorization(Policies.CompanyAdmin);
        categories.MapDelete("/{id:guid}", DeactivateCategoryAsync).RequireAuthorization(Policies.CompanyAdmin);

        var group = app.MapGroup("/api/assets").WithTags("Equipos").RequireAuthorization(Policies.Technician);
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Policies.CompanyAdmin);
        group.MapGet("/{id:guid}/history", GetHistoryAsync);
        group.MapPost("/{id:guid}/status", ChangeStatusAsync);

        var assignments = app.MapGroup("/api/assignments").WithTags("Asignaciones").RequireAuthorization(Policies.Technician);
        assignments.MapGet("/", ListAssignmentsAsync);
    }

    /// <param name="includeInactive">
    /// La pantalla de administración necesita ver también los tipos desactivados; los formularios
    /// de alta de equipo, sólo los activos.
    /// </param>
    private static async Task<IResult> ListCategoriesAsync(
        HelpdeskDbContext db, ITenantContext tenant, bool? includeInactive, CancellationToken ct)
    {
        var query = db.AssetCategories.AsNoTracking();
        if (includeInactive != true) query = query.Where(c => c.IsActive);

        // El conteo abarca todas las empresas, porque el catálogo es común al grupo.
        tenant.SetBypass(true);
        var items = await query
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new AssetCategoryDto(
                c.Id, c.Code, c.Name, c.Icon, c.RequiresSerial, c.TracksSpecs, c.SortOrder, c.IsActive,
                db.Assets.Count(a => a.CategoryId == c.Id && a.DeletedAt == null)))
            .ToListAsync(ct);
        tenant.SetBypass(false);

        return TypedResults.Ok(items);
    }

    private static async Task<IResult> CreateCategoryAsync(
        UpsertAssetCategoryRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        if (Validate(request) is { } problem) return problem;

        // El código sale del nombre: va impreso en cada etiqueta y no tiene por qué inventarlo nadie.
        var usados = await db.AssetCategories.IgnoreQueryFilters().Select(c => c.Code).ToListAsync(ct);
        var code = CatalogCode.From(request.Name, usados);

        // Si no indican orden, se coloca al final del catálogo.
        var sortOrder = request.SortOrder > 0
            ? request.SortOrder
            : (await db.AssetCategories.MaxAsync(c => (int?)c.SortOrder, ct) ?? 0) + 10;

        var category = new AssetCategory { Code = code, SortOrder = sortOrder };
        Apply(category, request);
        db.AssetCategories.Add(category);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/asset-categories/{category.Id}", new { category.Id, category.Code });
    }

    private static async Task<IResult> UpdateCategoryAsync(
        Guid id, UpsertAssetCategoryRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        if (Validate(request) is { } problem) return problem;

        var category = await db.AssetCategories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null) return TypedResults.NotFound();

        // El código NO se recalcula al renombrar: los equipos ya rotulados seguirían con el viejo
        // y la etiqueta física dejaría de coincidir con el catálogo.
        if (request.SortOrder > 0) category.SortOrder = request.SortOrder;
        Apply(category, request);

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Desactiva el tipo: deja de ofrecerse al registrar equipos, pero los que ya lo usan lo
    /// conservan y sus actas siguen imprimiéndose igual. No se borra nunca, para no romper el
    /// histórico.
    /// </summary>
    private static async Task<IResult> DeactivateCategoryAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var category = await db.AssetCategories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null) return TypedResults.NotFound();

        category.IsActive = false;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static IResult? Validate(UpsertAssetCategoryRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return TypedResults.Problem("El nombre del tipo es obligatorio.", statusCode: 400);

        return null;
    }

    private static void Apply(AssetCategory category, UpsertAssetCategoryRequest request)
    {
        category.Name = request.Name.Trim();
        category.Icon = string.IsNullOrWhiteSpace(request.Icon) ? null : request.Icon.Trim();
        category.RequiresSerial = request.RequiresSerial;
        category.TracksSpecs = request.TracksSpecs;
        category.IsActive = request.IsActive;
    }

    private static async Task<IResult> ListAsync(
        HelpdeskDbContext db, string? search, AssetStatus? status, Guid? categoryId, Guid? employeeId,
        Guid? locationId, int? page, int? pageSize, CancellationToken ct)
    {
        var (currentPage, size) = Paging.Normalize(page, pageSize);
        var query = db.Assets.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(a =>
                EF.Functions.ILike(a.AssetTag, term) ||
                EF.Functions.ILike(a.Name, term) ||
                (a.SerialNumber != null && EF.Functions.ILike(a.SerialNumber, term)) ||
                (a.Brand != null && EF.Functions.ILike(a.Brand, term)) ||
                (a.Model != null && EF.Functions.ILike(a.Model, term)));
        }

        if (status is { } assetStatus) query = query.Where(a => a.Status == assetStatus);
        if (categoryId is { } category) query = query.Where(a => a.CategoryId == category);
        if (employeeId is { } employee)
            query = query.Where(a => a.CurrentAssignment != null && a.CurrentAssignment.EmployeeId == employee);

        // Por ubicación se filtra por dónde está el equipo, no por quién lo custodia: la pregunta
        // que se hace desde el listado es «qué hay en esta sala», y ahí entra tanto el televisor en
        // servicio como la laptop que espera en la bodega.
        if (locationId is { } place) query = query.Where(a => a.LocationId == place);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(a => a.AssetTag)
            .Skip((currentPage - 1) * size)
            .Take(size)
            .Select(Project)
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<AssetDto>(items, total, currentPage, size));
    }

    private static async Task<IResult> GetAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var asset = await db.Assets.AsNoTracking().Where(a => a.Id == id).Select(Project).FirstOrDefaultAsync(ct);
        return asset is null ? TypedResults.NotFound() : TypedResults.Ok(asset);
    }

    private static async Task<IResult> CreateAsync(
        UpsertAssetRequest request, HelpdeskDbContext db, ICurrentUser currentUser,
        ITenantContext tenant, INumberSequenceService sequences, CancellationToken ct)
    {
        var category = await db.AssetCategories.FirstOrDefaultAsync(c => c.Id == request.CategoryId, ct);
        if (category is null) return TypedResults.Problem("El tipo de equipo no existe.", statusCode: 400);

        if (category.RequiresSerial && string.IsNullOrWhiteSpace(request.SerialNumber))
            return TypedResults.Problem($"El tipo \"{category.Name}\" requiere número de serie.", statusCode: 400);

        var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == tenant.CompanyId, ct);
        if (company is null) return TypedResults.Problem("Empresa no encontrada.", statusCode: 400);

        var asset = new Asset { AssetTag = await sequences.NextAssetTagAsync(company, category, ct) };
        Apply(asset, request);
        db.Assets.Add(asset);

        db.AssetEvents.Add(new AssetEvent
        {
            AssetId = asset.Id,
            Type = AssetEventType.Created,
            Description = $"Equipo registrado con etiqueta {asset.AssetTag}",
            PerformedBy = currentUser.FullName
        });

        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/assets/{asset.Id}", new { asset.Id });
    }

    private static async Task<IResult> UpdateAsync(
        Guid id, UpsertAssetRequest request, HelpdeskDbContext db, ICurrentUser currentUser, CancellationToken ct)
    {
        var asset = await db.Assets.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null) return TypedResults.NotFound();

        // El estado sólo se mueve por asignaciones/devoluciones o por el endpoint dedicado.
        var previousStatus = asset.Status;
        Apply(asset, request);
        asset.Status = previousStatus;

        db.AssetEvents.Add(new AssetEvent
        {
            AssetId = asset.Id,
            Type = AssetEventType.Updated,
            Description = "Ficha del equipo actualizada",
            PerformedBy = currentUser.FullName
        });

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> DeleteAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var asset = await db.Assets.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null) return TypedResults.NotFound();

        if (asset.Status == AssetStatus.Assigned)
            return TypedResults.Problem(
                "No se puede eliminar un equipo asignado. Registre primero el acta de devolución.", statusCode: 400);

        if (asset.Status == AssetStatus.InService)
            return TypedResults.Problem(
                "No se puede eliminar un equipo en servicio. Retírelo primero de su ubicación.", statusCode: 400);

        asset.DeletedAt = DateTimeOffset.UtcNow;
        asset.IsActive = false;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ChangeStatusAsync(
        Guid id, ChangeAssetStatusRequest request, HelpdeskDbContext db, ICurrentUser currentUser, CancellationToken ct)
    {
        var asset = await db.Assets.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null) return TypedResults.NotFound();

        if (asset.Status == AssetStatus.Assigned && request.Status != AssetStatus.Assigned)
            return TypedResults.Problem(
                "El equipo está asignado; use un acta de devolución para liberarlo.", statusCode: 400);

        if (asset.Status == AssetStatus.InService && request.Status != AssetStatus.InService)
            return TypedResults.Problem(
                "El equipo está en servicio; retírelo de su ubicación para liberarlo.", statusCode: 400);

        var previous = asset.Status;
        asset.Status = request.Status;
        if (request.Condition is { } condition) asset.Condition = condition;

        db.AssetEvents.Add(new AssetEvent
        {
            AssetId = asset.Id,
            Type = request.Status == AssetStatus.Retired ? AssetEventType.Retired : AssetEventType.StatusChanged,
            Description = $"Estado: {previous} → {request.Status}. {request.Reason}".Trim(),
            PerformedBy = currentUser.FullName
        });

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> GetHistoryAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var events = await db.AssetEvents.AsNoTracking()
            .Where(e => e.AssetId == id)
            .OrderByDescending(e => e.OccurredAt)
            .Select(e => new AssetHistoryEntry(
                e.Id, e.Type, e.Description, e.OccurredAt, e.PerformedBy, e.ActaId,
                db.Actas.Where(a => a.Id == e.ActaId).Select(a => a.Number).FirstOrDefault(),
                e.TicketId,
                db.Employees.Where(p => p.Id == e.EmployeeId).Select(p => p.FullName).FirstOrDefault()))
            .ToListAsync(ct);

        return TypedResults.Ok(events);
    }


    private static async Task<IResult> ListAssignmentsAsync(
        HelpdeskDbContext db, AssignmentStatus? status, Guid? employeeId, Guid? locationId, Guid? assetId,
        int? page, int? pageSize, CancellationToken ct)
    {
        var (currentPage, size) = Paging.Normalize(page, pageSize);
        var query = db.AssetAssignments.AsNoTracking();

        if (status is { } value) query = query.Where(a => a.Status == value);
        if (employeeId is { } employee) query = query.Where(a => a.EmployeeId == employee);
        if (locationId is { } place) query = query.Where(a => a.LocationId == place);
        if (assetId is { } asset) query = query.Where(a => a.AssetId == asset);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.AssignedAt)
            .Skip((currentPage - 1) * size)
            .Take(size)
            .Select(ProjectAssignment)
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<AssignmentDto>(items, total, currentPage, size));
    }

    /// <summary>
    /// Proyección de una tenencia, compartida por el listado general, la ficha de la persona y la
    /// de la ubicación. Vive aquí porque las tres pintan lo mismo y la regla de qué nombre mostrar
    /// —persona o sitio— no debe escribirse tres veces.
    /// </summary>
    internal static readonly Expression<Func<AssetAssignment, AssignmentDto>> ProjectAssignment = a => new AssignmentDto(
        a.Id, a.AssetId, a.Asset.AssetTag, a.Asset.Name, a.Asset.Category.Name,
        a.LocationId != null ? CustodyKind.Location : CustodyKind.Employee,
        a.EmployeeId, a.Employee != null ? a.Employee.FullName : null,
        a.LocationId, a.Location != null ? a.Location.Name : null,
        a.Employee != null ? a.Employee.FullName : (a.Location != null ? a.Location.Name : ""),
        a.AssignedAt, a.ExpectedReturnAt, a.ReturnedAt,
        a.Status, a.ConditionOnDelivery, a.ConditionOnReturn,
        a.DeliveryActa != null ? a.DeliveryActa.Number : null, a.DeliveryActaId,
        a.ReturnActa != null ? a.ReturnActa.Number : null, a.ReturnActaId, a.Notes);

    private static void Apply(Asset asset, UpsertAssetRequest request)
    {
        asset.Name = request.Name.Trim();
        asset.CategoryId = request.CategoryId;
        asset.Brand = request.Brand;
        asset.Model = request.Model;
        asset.SerialNumber = string.IsNullOrWhiteSpace(request.SerialNumber) ? null : request.SerialNumber.Trim();
        asset.Characteristics = request.Characteristics;
        asset.Storage = request.Storage;
        asset.Condition = request.Condition;
        asset.Status = request.Status;
        asset.PurchaseDate = request.PurchaseDate;
        asset.PurchaseCost = request.PurchaseCost;
        asset.Currency = request.Currency;
        asset.SupplierName = request.SupplierName;
        asset.InvoiceNumber = request.InvoiceNumber;
        asset.WarrantyUntil = request.WarrantyUntil;
        asset.LocationId = request.LocationId;
        asset.Notes = request.Notes;
        asset.MacAddress = request.MacAddress;
        asset.ImeiOrPhoneNumber = request.ImeiOrPhoneNumber;
    }

    /// <summary>
    /// Proyección compartida por el listado y el detalle. Es una expresión, no un método:
    /// así EF la traduce a SQL y trae las navegaciones en la misma consulta, en vez de
    /// materializar la entidad y evaluarla en memoria con las relaciones vacías.
    /// </summary>
    private static readonly Expression<Func<Asset, AssetDto>> Project = a => new AssetDto(
        a.Id, a.AssetTag, a.Name, a.CategoryId, a.Category.Name, a.Brand, a.Model, a.SerialNumber,
        a.Characteristics, a.Storage, a.Condition, a.Status, a.PurchaseDate, a.PurchaseCost, a.Currency,
        a.SupplierName, a.InvoiceNumber, a.WarrantyUntil,
        a.LocationId, a.Location != null ? a.Location.Name : null, a.Notes,
        a.CurrentAssignment == null
            ? null
            : new AssignmentSummary(
                a.CurrentAssignment.Id,
                a.CurrentAssignment.LocationId != null ? CustodyKind.Location : CustodyKind.Employee,
                a.CurrentAssignment.EmployeeId,
                a.CurrentAssignment.Employee != null ? a.CurrentAssignment.Employee.FullName : null,
                a.CurrentAssignment.Employee != null ? a.CurrentAssignment.Employee.Position : null,
                a.CurrentAssignment.LocationId,
                a.CurrentAssignment.Location != null ? a.CurrentAssignment.Location.Name : null,
                a.CurrentAssignment.Employee != null
                    ? a.CurrentAssignment.Employee.FullName
                    : (a.CurrentAssignment.Location != null ? a.CurrentAssignment.Location.Name : ""),
                a.CurrentAssignment.AssignedAt,
                a.CurrentAssignment.ExpectedReturnAt,
                a.CurrentAssignment.DeliveryActa != null ? a.CurrentAssignment.DeliveryActa.Number : null,
                a.CurrentAssignment.DeliveryActaId));
}

public record ChangeAssetStatusRequest(AssetStatus Status, AssetCondition? Condition = null, string? Reason = null);
