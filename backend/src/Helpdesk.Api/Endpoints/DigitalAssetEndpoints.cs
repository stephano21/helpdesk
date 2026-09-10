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

/// <summary>
/// Inventario digital: cuentas de proveedor, servicios, sitios, apps y sus credenciales,
/// organizados como un árbol de profundidad libre.
/// </summary>
public static class DigitalAssetEndpoints
{
    /// <summary>El detalle de auditoría se guarda en camelCase, igual que el resto de la API.</summary>
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public static void MapDigitalAssetEndpoints(this IEndpointRouteBuilder app)
    {
        var types = app.MapGroup("/api/digital-asset-types").WithTags("Inventario digital").RequireAuthorization(Policies.Technician);
        types.MapGet("/", ListTypesAsync);
        types.MapPost("/", CreateTypeAsync).RequireAuthorization(Policies.CompanyAdmin);
        types.MapPut("/{id:guid}", UpdateTypeAsync).RequireAuthorization(Policies.CompanyAdmin);

        var group = app.MapGroup("/api/digital-assets").WithTags("Inventario digital").RequireAuthorization(Policies.Technician);
        group.MapGet("/", ListTreeAsync);
        group.MapGet("/search", SearchAsync);
        group.MapGet("/expiring", ListExpiringAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPost("/{id:guid}/move", MoveAsync);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Policies.CompanyAdmin);
        group.MapGet("/deleted", ListDeletedAsync).RequireAuthorization(Policies.CompanyAdmin);
        group.MapPost("/{id:guid}/restore", RestoreAsync).RequireAuthorization(Policies.CompanyAdmin);

        group.MapPost("/{id:guid}/credentials", CreateCredentialAsync);
        group.MapPut("/credentials/{credentialId:guid}", UpdateCredentialAsync);
        group.MapDelete("/credentials/{credentialId:guid}", DeleteCredentialAsync).RequireAuthorization(Policies.CompanyAdmin);
        group.MapPost("/credentials/{credentialId:guid}/restore", RestoreCredentialAsync).RequireAuthorization(Policies.CompanyAdmin);
        group.MapPost("/credentials/{credentialId:guid}/reveal", RevealCredentialAsync);
        group.MapGet("/credentials/reveals", ListRevealsAsync).RequireAuthorization(Policies.CompanyAdmin);
    }

    // ---------- Tipos de nodo ----------

    private static async Task<IResult> ListTypesAsync(
        HelpdeskDbContext db, ITenantContext tenant, bool? includeInactive, CancellationToken ct)
    {
        var query = db.DigitalAssetTypes.AsNoTracking();
        if (includeInactive != true) query = query.Where(t => t.IsActive);

        tenant.SetBypass(true);
        var items = await query
            .OrderBy(t => t.SortOrder).ThenBy(t => t.Name)
            .Select(t => new DigitalAssetTypeDto(
                t.Id, t.Code, t.Name, t.Icon, t.IsContainer, t.IdentifierLabel, t.SortOrder, t.IsActive,
                db.DigitalAssets.Count(a => a.TypeId == t.Id && a.DeletedAt == null)))
            .ToListAsync(ct);
        tenant.SetBypass(false);

        return TypedResults.Ok(items);
    }

    private static async Task<IResult> CreateTypeAsync(
        DigitalAssetTypeInput request, HelpdeskDbContext db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return TypedResults.Problem("El nombre es obligatorio.", statusCode: 400);

        var usados = await db.DigitalAssetTypes.Select(t => t.Code).ToListAsync(ct);
        var code = CatalogCode.From(request.Name, usados);

        var type = new DigitalAssetType
        {
            Code = code,
            Name = request.Name.Trim(),
            Icon = request.Icon,
            IsContainer = request.IsContainer,
            IdentifierLabel = request.IdentifierLabel,
            SortOrder = request.SortOrder > 0
                ? request.SortOrder
                : (await db.DigitalAssetTypes.MaxAsync(t => (int?)t.SortOrder, ct) ?? 0) + 10,
            IsActive = request.IsActive,
        };

        db.DigitalAssetTypes.Add(type);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/digital-asset-types/{type.Id}", new { type.Id });
    }

    private static async Task<IResult> UpdateTypeAsync(
        Guid id, DigitalAssetTypeInput request, HelpdeskDbContext db, CancellationToken ct)
    {
        var type = await db.DigitalAssetTypes.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (type is null) return TypedResults.NotFound();

        type.Name = request.Name.Trim();
        type.Icon = request.Icon;
        type.IsContainer = request.IsContainer;
        type.IdentifierLabel = request.IdentifierLabel;
        if (request.SortOrder > 0) type.SortOrder = request.SortOrder;
        type.IsActive = request.IsActive;

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    // ---------- Árbol ----------

    /// <summary>
    /// Devuelve el árbol completo en una lista plana con ParentId y Depth. Son cientos de nodos,
    /// no miles: traerlos de una vez evita una petición por rama al desplegar.
    /// </summary>
    private static async Task<IResult> ListTreeAsync(
        HelpdeskDbContext db, bool? includeInactive, CancellationToken ct)
    {
        var query = db.DigitalAssets.AsNoTracking();
        if (includeInactive != true) query = query.Where(a => a.IsActive);

        var nodes = await query
            .OrderBy(a => a.Path)
            .Select(a => new DigitalAssetNode(
                a.Id, a.ParentId, a.TypeId, a.Type.Code, a.Type.Name, a.Type.Icon,
                a.Name, a.Identifier, a.Url, a.Provider, a.Region, a.Environment,
                a.IsPaid, a.Cost, a.Currency, a.BillingCycle, a.RenewsAt, a.Path, a.Depth, a.IsActive,
                a.Credentials.Count,
                db.DigitalAssets.Count(c => c.ParentId == a.Id && c.DeletedAt == null)))
            .ToListAsync(ct);

        return TypedResults.Ok(nodes);
    }

    private static async Task<IResult> GetAsync(
        Guid id, HelpdeskDbContext db, IDigitalAssetService tree, CancellationToken ct)
    {
        var asset = await db.DigitalAssets.AsNoTracking()
            .Include(a => a.Type)
            .Include(a => a.OwnerEmployee)
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (asset is null) return TypedResults.NotFound();

        var ancestors = await tree.GetAncestorsAsync(id, ct);

        var children = await db.DigitalAssets.AsNoTracking()
            .Where(a => a.ParentId == id)
            .OrderBy(a => a.Type.SortOrder).ThenBy(a => a.Name)
            .Select(a => new DigitalAssetNode(
                a.Id, a.ParentId, a.TypeId, a.Type.Code, a.Type.Name, a.Type.Icon,
                a.Name, a.Identifier, a.Url, a.Provider, a.Region, a.Environment,
                a.IsPaid, a.Cost, a.Currency, a.BillingCycle, a.RenewsAt, a.Path, a.Depth, a.IsActive,
                a.Credentials.Count,
                db.DigitalAssets.Count(c => c.ParentId == a.Id && c.DeletedAt == null)))
            .ToListAsync(ct);

        var credentials = await db.DigitalAssetCredentials.AsNoTracking()
            .Where(c => c.AssetId == id)
            .OrderBy(c => c.Label)
            .Select(c => new CredentialSummary(
                c.Id, c.Label, c.Kind, c.Username, c.Url, c.Notes, c.HasTwoFactor, c.TwoFactorNotes,
                c.RotatedAt, c.ExpiresAt, c.RevealCount, c.LastRevealedAt, c.LastRevealedBy))
            .ToListAsync(ct);

        return TypedResults.Ok(new DigitalAssetDetail(
            asset.Id, asset.ParentId, asset.TypeId, asset.Type.Name, asset.Type.IdentifierLabel,
            asset.Name, asset.Identifier, asset.Url, asset.Provider, asset.Region, asset.Environment,
            asset.IsPaid, asset.Cost, asset.Currency, asset.BillingCycle, asset.RenewsAt, asset.PaymentMethod,
            asset.OwnerEmployeeId, asset.OwnerEmployee?.FullName, asset.Notes, asset.Attributes,
            asset.Path, asset.Depth, asset.IsActive, asset.CreatedAt, asset.UpdatedAt,
            ancestors.Select(a => new BreadcrumbItem(a.Id, a.Name, a.Type?.Name ?? string.Empty)).ToList(),
            children, credentials));
    }

    /// <summary>
    /// Busca en nombre, identificador, URL, proveedor, región, notas y ruta completa, sin
    /// distinguir mayúsculas ni tildes. La ruta es lo que responde «¿en qué cuenta y región está?».
    /// </summary>
    private static async Task<IResult> SearchAsync(
        HelpdeskDbContext db, string? q, Guid? typeId, DigitalEnvironment? environment,
        bool? onlyPaid, int? limit, CancellationToken ct)
    {
        var query = db.DigitalAssets.AsNoTracking().Where(a => a.IsActive);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var needle = IDigitalAssetService.Normalize(q);
            query = query.Where(a => a.SearchText.Contains(needle));
        }

        if (typeId is { } type) query = query.Where(a => a.TypeId == type);
        if (environment is { } env) query = query.Where(a => a.Environment == env);
        if (onlyPaid == true) query = query.Where(a => a.IsPaid);

        var results = await query
            .OrderBy(a => a.Depth).ThenBy(a => a.Path)
            .Take(Math.Clamp(limit ?? 100, 1, 300))
            .Select(a => new DigitalAssetSearchResult(
                a.Id, a.Name, a.Type.Name, a.Type.Icon, a.Path, a.Identifier, a.Url,
                a.Provider, a.Region, a.Environment, a.Credentials.Count))
            .ToListAsync(ct);

        return TypedResults.Ok(results);
    }

    /// <summary>Renovaciones de servicios y credenciales por vencer, en una sola lista ordenada.</summary>
    private static async Task<IResult> ListExpiringAsync(HelpdeskDbContext db, int? days, CancellationToken ct)
    {
        var horizon = DateOnly.FromDateTime(DateTime.UtcNow.Date).AddDays(Math.Clamp(days ?? 60, 1, 365));
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        var renewals = await db.DigitalAssets.AsNoTracking()
            .Where(a => a.IsActive && a.RenewsAt != null && a.RenewsAt <= horizon)
            .Select(a => new { a.Id, a.Name, a.Path, Date = a.RenewsAt!.Value, a.Cost, a.Currency, a.BillingCycle })
            .ToListAsync(ct);

        var credentials = await db.DigitalAssetCredentials.AsNoTracking()
            .Where(c => c.ExpiresAt != null && c.ExpiresAt <= horizon)
            .Select(c => new { c.AssetId, AssetName = c.Asset.Name, c.Asset.Path, c.Label, Date = c.ExpiresAt!.Value })
            .ToListAsync(ct);

        var items = renewals
            .Select(r => new UpcomingExpiry(
                r.Id, r.Name, r.Path, "Renovación",
                r.BillingCycle == BillingCycle.Annual ? "Pago anual" : "Pago del servicio",
                r.Date, r.Date.DayNumber - today.DayNumber, r.Cost, r.Currency))
            .Concat(credentials.Select(c => new UpcomingExpiry(
                c.AssetId, c.AssetName, c.Path, "Credencial", c.Label,
                c.Date, c.Date.DayNumber - today.DayNumber, null, null)))
            .OrderBy(i => i.Date)
            .ToList();

        return TypedResults.Ok(items);
    }

    // ---------- Alta, edición y movimiento ----------

    private static async Task<IResult> CreateAsync(
        UpsertDigitalAssetRequest request, HelpdeskDbContext db,
        IDigitalAssetService tree, CancellationToken ct)
    {
        if (Validate(request) is { } problem) return problem;

        if (!await db.DigitalAssetTypes.AnyAsync(t => t.Id == request.TypeId, ct))
            return TypedResults.Problem("El tipo de nodo no existe.", statusCode: 400);

        if (request.ParentId is { } parentId && !await db.DigitalAssets.AnyAsync(a => a.Id == parentId, ct))
            return TypedResults.Problem("El nodo padre no existe.", statusCode: 400);

        var asset = new DigitalAsset { TypeId = request.TypeId, ParentId = request.ParentId };
        Apply(asset, request);
        db.DigitalAssets.Add(asset);
        await db.SaveChangesAsync(ct);

        // La ruta y el texto de búsqueda se derivan del padre, así que se calculan tras guardar.
        await tree.RefreshBranchAsync(asset.Id, ct);
        return TypedResults.Created($"/api/digital-assets/{asset.Id}", new { asset.Id });
    }

    private static async Task<IResult> UpdateAsync(
        Guid id, UpsertDigitalAssetRequest request, HelpdeskDbContext db,
        IDigitalAssetService tree, CancellationToken ct)
    {
        if (Validate(request) is { } problem) return problem;

        var asset = await db.DigitalAssets.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null) return TypedResults.NotFound();

        asset.TypeId = request.TypeId;
        Apply(asset, request);
        await db.SaveChangesAsync(ct);

        // Renombrar cambia la ruta de toda la rama que cuelga debajo.
        await tree.RefreshBranchAsync(asset.Id, ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> MoveAsync(
        Guid id, MoveDigitalAssetRequest request, IDigitalAssetService tree, CancellationToken ct)
    {
        await tree.MoveAsync(id, request.ParentId, ct);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Borra el nodo y toda su rama. Se exige confirmar la cantidad de nodos que se van a perder
    /// para que nadie elimine una cuenta entera creyendo que borra un sitio.
    /// </summary>
    /// <summary>
    /// Inactiva el nodo y todo lo que cuelga de él. No se borra nada: la rama deja de listarse pero
    /// sus credenciales y su bitácora siguen ahí, y se puede restaurar entera desde la papelera.
    /// </summary>
    private static async Task<IResult> DeleteAsync(
        Guid id, HelpdeskDbContext db, ICurrentUser currentUser, bool? confirmBranch, CancellationToken ct)
    {
        var asset = await db.DigitalAssets.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null) return TypedResults.NotFound();

        var all = await db.DigitalAssets.Select(a => new { a.Id, a.ParentId }).ToListAsync(ct);
        var byParent = all.Where(a => a.ParentId is not null)
            .GroupBy(a => a.ParentId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());

        var branch = new List<Guid> { id };
        for (var i = 0; i < branch.Count; i++)
            if (byParent.TryGetValue(branch[i], out var children)) branch.AddRange(children);

        if (branch.Count > 1 && confirmBranch != true)
            return TypedResults.Problem(
                $"Este nodo tiene {branch.Count - 1} descendiente(s) que también se inactivarán. " +
                "Repita la operación confirmando la inactivación de la rama.",
                statusCode: 409);

        // Una sola marca de tiempo para toda la operación: es lo que permite restaurar después
        // exactamente lo que se inactivó junto, sin arrastrar lo que ya estaba de baja.
        var momento = DateTimeOffset.UtcNow;

        var nodos = await db.DigitalAssets.Where(a => branch.Contains(a.Id)).ToListAsync(ct);
        foreach (var nodo in nodos) { nodo.DeletedAt = momento; nodo.IsActive = false; }

        var credenciales = await db.DigitalAssetCredentials
            .Where(c => branch.Contains(c.AssetId)).ToListAsync(ct);
        foreach (var credencial in credenciales) credencial.DeletedAt = momento;

        db.AuditLogs.Add(new AuditLog
        {
            CompanyId = asset.CompanyId,
            UserId = currentUser.UserId,
            UserName = currentUser.FullName,
            Action = "digital-asset.delete",
            EntityType = nameof(DigitalAsset),
            EntityId = id,
            Data = JsonSerializer.Serialize(
                new { asset.Name, asset.Path, nodes = nodos.Count, credentials = credenciales.Count, deletedAt = momento },
                AuditJson),
            IpAddress = currentUser.IpAddress,
        });

        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(new { deletedNodes = nodos.Count, deletedCredentials = credenciales.Count });
    }

    /// <summary>
    /// Papelera del inventario digital: nodos y credenciales inactivados, para poder devolverlos.
    /// </summary>
    private static async Task<IResult> ListDeletedAsync(HelpdeskDbContext db, CancellationToken ct)
    {
        var nodos = await db.DigitalAssets.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.DeletedAt != null && a.CompanyId == db.Tenant.CompanyId)
            .OrderByDescending(a => a.DeletedAt).ThenBy(a => a.Path)
            .Select(a => new DeletedDigitalAssetDto(
                a.Id, a.Name, a.Path, a.Type.Name, a.Depth, a.DeletedAt!.Value,
                // Si el padre también está de baja, este nodo cayó dentro de una rama: restaurarlo
                // suelto no serviría de nada, así que la interfaz ofrece la raíz de la rama.
                a.ParentId != null && db.DigitalAssets.IgnoreQueryFilters()
                    .Any(p => p.Id == a.ParentId && p.DeletedAt != null),
                // Se cuentan las de toda la operación, no las del nodo suelto: es lo que volverá
                // al restaurar, y la papelera sólo ofrece la raíz de cada rama.
                db.DigitalAssetCredentials.IgnoreQueryFilters()
                    .Count(c => c.CompanyId == a.CompanyId && c.DeletedAt == a.DeletedAt)))
            .ToListAsync(ct);

        var credenciales = await db.DigitalAssetCredentials.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.DeletedAt != null && c.CompanyId == db.Tenant.CompanyId && c.Asset.DeletedAt == null)
            .OrderByDescending(c => c.DeletedAt)
            .Select(c => new DeletedCredentialDto(
                c.Id, c.Label, c.Kind.ToString(), c.Asset.Name, c.Asset.Path, c.DeletedAt!.Value))
            .ToListAsync(ct);

        return TypedResults.Ok(new { nodes = nodos, credentials = credenciales });
    }

    /// <summary>
    /// Devuelve el nodo al árbol junto con lo que se inactivó en la misma operación. También
    /// reactiva a sus ancestros si hiciera falta, porque si no el nodo quedaría inalcanzable.
    /// </summary>
    private static async Task<IResult> RestoreAsync(
        Guid id, HelpdeskDbContext db, ICurrentUser currentUser, CancellationToken ct)
    {
        var asset = await db.DigitalAssets.IgnoreQueryFilters()
            .FirstOrDefaultAsync(a => a.Id == id && a.CompanyId == db.Tenant.CompanyId, ct);
        if (asset is null) return TypedResults.NotFound();
        if (asset.DeletedAt is null)
            return TypedResults.Problem("Este nodo ya está activo.", statusCode: 400);

        var momento = asset.DeletedAt.Value;
        var todos = await db.DigitalAssets.IgnoreQueryFilters()
            .Where(a => a.CompanyId == db.Tenant.CompanyId)
            .Select(a => new { a.Id, a.ParentId, a.DeletedAt })
            .ToListAsync(ct);
        var porId = todos.ToDictionary(a => a.Id);
        var porPadre = todos.Where(a => a.ParentId is not null)
            .GroupBy(a => a.ParentId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());

        // Descendientes inactivados en la misma operación: lo que se fue junto, vuelve junto.
        var rama = new List<Guid> { id };
        for (var i = 0; i < rama.Count; i++)
            if (porPadre.TryGetValue(rama[i], out var hijos))
                rama.AddRange(hijos.Where(h => porId[h].DeletedAt == momento));

        // Ancestros de baja: se reactivan solos, sin arrastrar a sus otros hijos.
        var actual = porId[id].ParentId;
        while (actual is { } padreId && porId.TryGetValue(padreId, out var padre))
        {
            if (padre.DeletedAt is not null) rama.Add(padreId);
            actual = padre.ParentId;
        }

        var nodos = await db.DigitalAssets.IgnoreQueryFilters()
            .Where(a => rama.Contains(a.Id)).ToListAsync(ct);
        foreach (var nodo in nodos) { nodo.DeletedAt = null; nodo.IsActive = true; }

        var credenciales = await db.DigitalAssetCredentials.IgnoreQueryFilters()
            .Where(c => rama.Contains(c.AssetId) && c.DeletedAt == momento).ToListAsync(ct);
        foreach (var credencial in credenciales) credencial.DeletedAt = null;

        db.AuditLogs.Add(new AuditLog
        {
            CompanyId = asset.CompanyId,
            UserId = currentUser.UserId,
            UserName = currentUser.FullName,
            Action = "digital-asset.restore",
            EntityType = nameof(DigitalAsset),
            EntityId = id,
            Data = JsonSerializer.Serialize(
                new { asset.Name, asset.Path, nodes = nodos.Count, credentials = credenciales.Count }, AuditJson),
            IpAddress = currentUser.IpAddress,
        });

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new { restoredNodes = nodos.Count, restoredCredentials = credenciales.Count });
    }

    // ---------- Credenciales ----------

    private static async Task<IResult> CreateCredentialAsync(
        Guid id, UpsertCredentialRequest request, HelpdeskDbContext db,
        ISecretProtector protector, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Label))
            return TypedResults.Problem("Indique para qué es la credencial.", statusCode: 400);
        if (string.IsNullOrWhiteSpace(request.Secret))
            return TypedResults.Problem("El secreto es obligatorio.", statusCode: 400);

        var asset = await db.DigitalAssets.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null) return TypedResults.NotFound();

        var credential = new DigitalAssetCredential
        {
            CompanyId = asset.CompanyId,
            AssetId = asset.Id,
            SecretEncrypted = protector.Protect(request.Secret),
        };
        ApplyCredential(credential, request);

        db.DigitalAssetCredentials.Add(credential);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/digital-assets/credentials/{credential.Id}", new { credential.Id });
    }

    private static async Task<IResult> UpdateCredentialAsync(
        Guid credentialId, UpsertCredentialRequest request, HelpdeskDbContext db,
        ISecretProtector protector, CancellationToken ct)
    {
        var credential = await db.DigitalAssetCredentials.FirstOrDefaultAsync(c => c.Id == credentialId, ct);
        if (credential is null) return TypedResults.NotFound();

        ApplyCredential(credential, request);

        // Secreto vacío al editar = conservar el actual, para poder corregir la etiqueta sin retipearlo.
        if (!string.IsNullOrWhiteSpace(request.Secret))
        {
            credential.SecretEncrypted = protector.Protect(request.Secret);
            credential.RotatedAt = request.RotatedAt ?? DateOnly.FromDateTime(DateTime.UtcNow.Date);
        }

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> DeleteCredentialAsync(
        Guid credentialId, HelpdeskDbContext db, ICurrentUser currentUser, CancellationToken ct)
    {
        var credential = await db.DigitalAssetCredentials
            .Include(c => c.Asset)
            .FirstOrDefaultAsync(c => c.Id == credentialId, ct);
        if (credential is null) return TypedResults.NotFound();

        db.AuditLogs.Add(new AuditLog
        {
            CompanyId = credential.CompanyId,
            UserId = currentUser.UserId,
            UserName = currentUser.FullName,
            Action = "credential.delete",
            EntityType = nameof(DigitalAssetCredential),
            EntityId = credentialId,
            Data = JsonSerializer.Serialize(new { credential.Label, asset = credential.Asset.Path }, AuditJson),
            IpAddress = currentUser.IpAddress,
        });

        credential.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> RestoreCredentialAsync(
        Guid credentialId, HelpdeskDbContext db, ICurrentUser currentUser, CancellationToken ct)
    {
        var credential = await db.DigitalAssetCredentials.IgnoreQueryFilters()
            .Include(c => c.Asset)
            .FirstOrDefaultAsync(c => c.Id == credentialId && c.CompanyId == db.Tenant.CompanyId, ct);
        if (credential is null) return TypedResults.NotFound();
        if (credential.DeletedAt is null)
            return TypedResults.Problem("Esta credencial ya está activa.", statusCode: 400);
        if (credential.Asset.DeletedAt is not null)
            return TypedResults.Problem(
                $"Restaure primero el nodo «{credential.Asset.Name}»; la credencial vuelve con él.",
                statusCode: 400);

        credential.DeletedAt = null;

        db.AuditLogs.Add(new AuditLog
        {
            CompanyId = credential.CompanyId,
            UserId = currentUser.UserId,
            UserName = currentUser.FullName,
            Action = "credential.restore",
            EntityType = nameof(DigitalAssetCredential),
            EntityId = credentialId,
            Data = JsonSerializer.Serialize(new { credential.Label, asset = credential.Asset.Path }, AuditJson),
            IpAddress = currentUser.IpAddress,
        });

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Devuelve el secreto en claro. Es la única vía para leerlo y siempre deja rastro: quién,
    /// cuándo y desde qué IP. El administrador puede revisar ese historial.
    /// </summary>
    private static async Task<IResult> RevealCredentialAsync(
        Guid credentialId, HelpdeskDbContext db, ISecretProtector protector,
        ICurrentUser currentUser, CancellationToken ct)
    {
        var credential = await db.DigitalAssetCredentials
            .Include(c => c.Asset)
            .FirstOrDefaultAsync(c => c.Id == credentialId, ct);
        if (credential is null) return TypedResults.NotFound();

        string secret;
        try { secret = protector.Unprotect(credential.SecretEncrypted); }
        catch
        {
            return TypedResults.Problem(
                "No se pudo descifrar la credencial. Suele pasar cuando se restauró un respaldo con " +
                "una clave de cifrado distinta a la original; habrá que volver a escribirla.",
                statusCode: 500);
        }

        credential.RevealCount++;
        credential.LastRevealedAt = DateTimeOffset.UtcNow;
        credential.LastRevealedBy = currentUser.FullName;

        db.AuditLogs.Add(new AuditLog
        {
            CompanyId = credential.CompanyId,
            UserId = currentUser.UserId,
            UserName = currentUser.FullName,
            Action = "credential.reveal",
            EntityType = nameof(DigitalAssetCredential),
            EntityId = credentialId,
            Data = JsonSerializer.Serialize(new { credential.Label, asset = credential.Asset.Path }, AuditJson),
            IpAddress = currentUser.IpAddress,
        });

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new RevealedCredential(credential.Id, credential.Label, credential.Username, secret));
    }

    /// <summary>Historial de revelaciones, para que el administrador sepa quién vio qué.</summary>
    private static async Task<IResult> ListRevealsAsync(HelpdeskDbContext db, int? limit, CancellationToken ct)
    {
        var items = await db.AuditLogs.AsNoTracking()
            .Where(l => l.Action == "credential.reveal")
            .OrderByDescending(l => l.CreatedAt)
            .Take(Math.Clamp(limit ?? 100, 1, 500))
            .Select(l => new { l.Id, l.UserName, l.CreatedAt, l.IpAddress, l.Data })
            .ToListAsync(ct);

        return TypedResults.Ok(items);
    }

    // ---------- Utilidades ----------

    private static IResult? Validate(UpsertDigitalAssetRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return TypedResults.Problem("El nombre es obligatorio.", statusCode: 400);

        if (request.IsPaid && request.Cost is < 0)
            return TypedResults.Problem("El costo no puede ser negativo.", statusCode: 400);

        if (!string.IsNullOrWhiteSpace(request.Attributes))
        {
            try { JsonDocument.Parse(request.Attributes); }
            catch (JsonException) { return TypedResults.Problem("Los campos adicionales no son un JSON válido.", statusCode: 400); }
        }

        return null;
    }

    private static void Apply(DigitalAsset asset, UpsertDigitalAssetRequest request)
    {
        asset.Name = request.Name.Trim();
        asset.Identifier = Clean(request.Identifier);
        asset.Url = Clean(request.Url);
        asset.Provider = Clean(request.Provider);
        asset.Region = Clean(request.Region);
        asset.Environment = request.Environment;
        asset.IsPaid = request.IsPaid;
        asset.Cost = request.IsPaid ? request.Cost : null;
        asset.Currency = request.Currency;
        asset.BillingCycle = request.IsPaid ? request.BillingCycle : BillingCycle.None;
        asset.RenewsAt = request.IsPaid ? request.RenewsAt : null;
        asset.PaymentMethod = request.IsPaid ? Clean(request.PaymentMethod) : null;
        asset.OwnerEmployeeId = request.OwnerEmployeeId;
        asset.Notes = Clean(request.Notes);
        asset.Attributes = Clean(request.Attributes);
        asset.IsActive = request.IsActive;
    }

    private static void ApplyCredential(DigitalAssetCredential credential, UpsertCredentialRequest request)
    {
        credential.Label = request.Label.Trim();
        credential.Kind = request.Kind;
        credential.Username = Clean(request.Username);
        credential.Url = Clean(request.Url);
        credential.Notes = Clean(request.Notes);
        credential.HasTwoFactor = request.HasTwoFactor;
        credential.TwoFactorNotes = Clean(request.TwoFactorNotes);
        credential.ExpiresAt = request.ExpiresAt;
        if (request.RotatedAt is { } rotated) credential.RotatedAt = rotated;
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>El código corto lo deriva el servidor del nombre; no se teclea ni cambia después.</summary>
public record DigitalAssetTypeInput(
    string Name, string? Icon = null, bool IsContainer = false,
    string? IdentifierLabel = null, int SortOrder = 0, bool IsActive = true);
