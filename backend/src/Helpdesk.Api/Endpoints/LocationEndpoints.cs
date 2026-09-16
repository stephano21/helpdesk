using System.Linq.Expressions;
using Helpdesk.Api.Auth;
using Helpdesk.Api.Common;
using Helpdesk.Api.Contracts;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

/// <summary>
/// Ubicaciones de la oficina y los equipos que viven en ellas. Es la contraparte de
/// <see cref="EmployeeEndpoints"/>: allí la pregunta es qué tiene cada persona, aquí qué hay en
/// cada sala.
/// </summary>
public static class LocationEndpoints
{
    public static void MapLocationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/locations").WithTags("Ubicaciones").RequireAuthorization(Policies.Technician);

        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapGet("/{id:guid}/assets", GetAssetsAsync);

        // Crear y renombrar ubicaciones es administrar el catálogo del sitio; mover equipos
        // dentro y fuera es trabajo diario del técnico.
        group.MapPost("/", CreateAsync).RequireAuthorization(Policies.CompanyAdmin);
        group.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(Policies.CompanyAdmin);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Policies.CompanyAdmin);

        group.MapPost("/{id:guid}/place-in-service", PlaceInServiceAsync);
        group.MapPost("/{id:guid}/remove-from-service", RemoveFromServiceAsync);
    }

    /// <param name="includeInactive">La pantalla de administración ve también las desactivadas; los formularios, no.</param>
    private static async Task<IResult> ListAsync(
        HelpdeskDbContext db, string? search, bool? includeInactive, CancellationToken ct)
    {
        var query = db.Locations.AsNoTracking();
        if (includeInactive != true) query = query.Where(l => l.IsActive);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(l =>
                EF.Functions.ILike(l.Name, term) ||
                (l.Description != null && EF.Functions.ILike(l.Description, term)));
        }

        var items = await query.OrderBy(l => l.Name).Select(Project(db)).ToListAsync(ct);
        return TypedResults.Ok(items);
    }

    private static async Task<IResult> GetAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var location = await db.Locations.AsNoTracking().Where(l => l.Id == id).Select(Project(db)).FirstOrDefaultAsync(ct);
        return location is null ? TypedResults.NotFound() : TypedResults.Ok(location);
    }

    private static async Task<IResult> CreateAsync(
        UpsertLocationRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        if (await ValidateAsync(request, null, db, ct) is { } problem) return problem;

        var location = new Location();
        Apply(location, request);
        db.Locations.Add(location);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/locations/{location.Id}", new { location.Id });
    }

    private static async Task<IResult> UpdateAsync(
        Guid id, UpsertLocationRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (location is null) return TypedResults.NotFound();
        if (await ValidateAsync(request, id, db, ct) is { } problem) return problem;

        Apply(location, request);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Baja lógica. Se bloquea si todavía hay equipos en servicio: borrar la sala no retira el
    /// televisor, sólo dejaría al televisor sin quién responda por él.
    /// </summary>
    private static async Task<IResult> DeleteAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (location is null) return TypedResults.NotFound();

        var inService = await db.AssetAssignments
            .CountAsync(a => a.LocationId == id && a.Status == AssignmentStatus.Active, ct);
        if (inService > 0)
            return TypedResults.Problem(
                $"No se puede eliminar: hay {inService} equipo(s) en servicio en esta ubicación. Retírelos primero.",
                statusCode: 400);

        // Los equipos que sólo la tienen como ubicación física sí se pueden soltar: nadie responde
        // por ellos a través de la ubicación, es un dato de referencia.
        await db.Assets.Where(a => a.LocationId == id).ExecuteUpdateAsync(s => s.SetProperty(a => a.LocationId, (Guid?)null), ct);

        location.DeletedAt = DateTimeOffset.UtcNow;
        location.IsActive = false;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>Tenencias de la ubicación. Por defecto sólo las vigentes; con includeHistory=true, todas.</summary>
    private static async Task<IResult> GetAssetsAsync(
        Guid id, HelpdeskDbContext db, bool? includeHistory, CancellationToken ct)
    {
        var query = db.AssetAssignments.AsNoTracking().Where(a => a.LocationId == id);
        if (includeHistory != true) query = query.Where(a => a.Status == AssignmentStatus.Active);

        var items = await query
            .OrderByDescending(a => a.AssignedAt)
            .Select(AssetEndpoints.ProjectAssignment)
            .ToListAsync(ct);

        return TypedResults.Ok(items);
    }

    private static async Task<IResult> PlaceInServiceAsync(
        Guid id, PlaceInServiceApiRequest request, HttpContext http, HelpdeskDbContext db,
        IAssetCustodyService custody, IActaService actas, IFileStorage storage, CancellationToken ct)
    {
        var companyId = http.User.CompanyId();

        if (!request.IssueActa)
        {
            await custody.PlaceInServiceAsync(
                companyId, new PlaceInServiceRequest(id, request.AssetIds, request.Date, request.Notes), ct);
            return TypedResults.Ok(new { actaId = (Guid?)null, number = (string?)null });
        }

        var acta = await actas.CreateDeliveryAsync(companyId, new DeliveryActaRequest(
            ReceiverEmployeeId: null,
            AssetIds: request.AssetIds,
            ActaDate: request.Date,
            Observations: request.Notes,
            LocationId: id), ct);

        if (request.EmitterSignatureId is { } signatureId)
            await ActaEndpoints.ApplySavedSignatureAsync(db, actas, storage, acta.Id, isEmitter: true, signatureId, ct);

        return TypedResults.Ok(new { actaId = (Guid?)acta.Id, number = (string?)acta.Number });
    }

    private static async Task<IResult> RemoveFromServiceAsync(
        Guid id, RemoveFromServiceApiRequest request, HttpContext http, HelpdeskDbContext db,
        IAssetCustodyService custody, IActaService actas, IFileStorage storage, CancellationToken ct)
    {
        var companyId = http.User.CompanyId();

        if (!request.IssueActa)
        {
            var lines = request.Lines
                .Select(l => new RemoveFromServiceLine(l.AssignmentId, l.ConditionOnReturn, l.NewStatus))
                .ToList();

            await custody.RemoveFromServiceAsync(
                companyId, new RemoveFromServiceRequest(id, lines, request.Date, request.Notes), ct);
            return TypedResults.Ok(new { actaId = (Guid?)null, number = (string?)null });
        }

        var actaLines = request.Lines
            .Select(l => new ReturnActaLine(l.AssignmentId, l.ConditionOnReturn, l.NewStatus))
            .ToList();

        var acta = await actas.CreateReturnAsync(companyId, new ReturnActaRequest(
            EmployeeId: null,
            Lines: actaLines,
            ActaDate: request.Date,
            Observations: request.Notes,
            LocationId: id), ct);

        // En una devolución TI es el receptor, así que su firma va del lado del receptor.
        if (request.ReceiverSignatureId is { } signatureId)
            await ActaEndpoints.ApplySavedSignatureAsync(db, actas, storage, acta.Id, isEmitter: false, signatureId, ct);

        return TypedResults.Ok(new { actaId = (Guid?)acta.Id, number = (string?)acta.Number });
    }

    private static async Task<IResult?> ValidateAsync(
        UpsertLocationRequest request, Guid? id, HelpdeskDbContext db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return TypedResults.Problem("El nombre de la ubicación es obligatorio.", statusCode: 400);

        var name = request.Name.Trim();
        var taken = await db.Locations.AnyAsync(l => l.Name.ToLower() == name.ToLower() && l.Id != id, ct);
        if (taken)
            return TypedResults.Problem($"Ya existe una ubicación llamada «{name}».", statusCode: 400);

        if (request.ResponsibleEmployeeId is { } responsibleId
            && !await db.Employees.AnyAsync(e => e.Id == responsibleId, ct))
            return TypedResults.Problem("El responsable indicado no existe en esta empresa.", statusCode: 400);

        return null;
    }

    private static void Apply(Location location, UpsertLocationRequest request)
    {
        location.Name = request.Name.Trim();
        location.Kind = request.Kind;
        location.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        location.ResponsibleEmployeeId = request.ResponsibleEmployeeId;
        location.IsActive = request.IsActive;
    }

    /// <summary>
    /// Los dos conteos responden preguntas distintas y por eso van los dos: cuántos equipos
    /// custodia el área, y cuántos hay físicamente en el sitio —una laptop en la bodega de TI
    /// está ahí sin que la bodega responda por ella—.
    /// </summary>
    private static Expression<Func<Location, LocationDto>> Project(HelpdeskDbContext db) => l => new LocationDto(
        l.Id, l.Name, l.Kind, l.Description,
        l.ResponsibleEmployeeId,
        l.ResponsibleEmployee != null ? l.ResponsibleEmployee.FullName : null,
        l.ResponsibleEmployee != null ? l.ResponsibleEmployee.Position : null,
        l.IsActive,
        db.AssetAssignments.Count(a => a.LocationId == l.Id && a.Status == AssignmentStatus.Active),
        db.Assets.Count(a => a.LocationId == l.Id));
}
