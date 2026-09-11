using Helpdesk.Api.Auth;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

/// <summary>
/// Respaldos de la base. El volcado incluye a todas las empresas, las contraseñas de los usuarios
/// y las credenciales del inventario, así que sólo lo maneja el superadministrador.
/// </summary>
public static class BackupEndpoints
{
    public static void MapBackupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/backups").WithTags("Respaldos")
            .RequireAuthorization(Policies.SuperAdmin);

        group.MapGet("/", ListAsync);
        group.MapGet("/status", StatusAsync);
        group.MapPost("/", StartAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapGet("/{id:guid}/download", DownloadAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(
        HelpdeskDbContext db, ITenantContext tenant, int? limit, CancellationToken ct)
    {
        // La tabla no pertenece a ninguna empresa; sin el bypass el filtro global la dejaría vacía.
        tenant.SetBypass(true);
        var items = await db.BackupRuns.AsNoTracking()
            .OrderByDescending(r => r.StartedAt)
            .Take(Math.Clamp(limit ?? 50, 1, 200))
            .Select(r => Project(r))
            .ToListAsync(ct);
        tenant.SetBypass(false);

        return TypedResults.Ok(items);
    }

    /// <summary>Dice si el sistema puede respaldar y dónde quedarían los archivos.</summary>
    private static async Task<IResult> StatusAsync(
        IDatabaseBackupService backups, IFileStorage storage, HelpdeskDbContext db,
        ITenantContext tenant, CancellationToken ct)
    {
        var (ok, detalle) = await backups.CheckToolingAsync(ct);

        tenant.SetBypass(true);
        var enCurso = await db.BackupRuns.AnyAsync(r => r.Status == BackupStatus.Running, ct);
        var ultimo = await db.BackupRuns.AsNoTracking()
            .Where(r => r.Status == BackupStatus.Completed)
            .OrderByDescending(r => r.StartedAt)
            .Select(r => (DateTimeOffset?)r.StartedAt)
            .FirstOrDefaultAsync(ct);
        tenant.SetBypass(false);

        return TypedResults.Ok(new
        {
            canBackup = ok,
            tool = detalle,
            storage = storage.ProviderName,
            running = enCurso,
            lastCompletedAt = ultimo,
        });
    }

    private static async Task<IResult> StartAsync(
        IDatabaseBackupService backups, ICurrentUser currentUser, CancellationToken ct)
    {
        var (ok, detalle) = await backups.CheckToolingAsync(ct);
        if (!ok)
            return TypedResults.Problem(
                $"El servidor no puede generar respaldos: {detalle}", statusCode: 503);

        try
        {
            var run = await backups.StartAsync(currentUser.UserId, currentUser.FullName, ct);
            return TypedResults.Accepted($"/api/backups/{run.Id}", new { run.Id, run.FileName });
        }
        catch (InvalidOperationException ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: 409);
        }
    }

    private static async Task<IResult> GetAsync(
        Guid id, HelpdeskDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        tenant.SetBypass(true);
        var run = await db.BackupRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        tenant.SetBypass(false);

        return run is null ? TypedResults.NotFound() : TypedResults.Ok(Project(run));
    }

    /// <summary>Entrega el volcado ya descifrado, tal como lo espera <c>pg_restore</c>.</summary>
    private static async Task<IResult> DownloadAsync(
        Guid id, HelpdeskDbContext db, IDatabaseBackupService backups, ICurrentUser currentUser,
        ITenantContext tenant, CancellationToken ct)
    {
        tenant.SetBypass(true);
        var run = await db.BackupRuns.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (run is null) { tenant.SetBypass(false); return TypedResults.NotFound(); }

        if (run.Status != BackupStatus.Completed)
            { tenant.SetBypass(false); return TypedResults.Problem("El respaldo no está disponible.", statusCode: 400); }

        var contenido = await backups.OpenAsync(run, ct);
        if (contenido is null)
            { tenant.SetBypass(false); return TypedResults.Problem("El archivo ya no está en el almacén.", statusCode: 404); }

        // Descargar un volcado completo es un evento que conviene poder rastrear después.
        db.AuditLogs.Add(new AuditLog
        {
            UserId = currentUser.UserId,
            UserName = currentUser.FullName,
            Action = "backup.download",
            EntityType = nameof(BackupRun),
            EntityId = run.Id,
            IpAddress = currentUser.IpAddress,
        });
        await db.SaveChangesAsync(ct);
        tenant.SetBypass(false);

        return TypedResults.File(contenido, "application/octet-stream", run.FileName);
    }

    /// <summary>
    /// Retira el respaldo: la anotación queda —sirve para saber que existió y quién lo quitó— pero
    /// el archivo sí se borra del almacén, que es justamente lo que se quiere al eliminarlo.
    /// </summary>
    private static async Task<IResult> DeleteAsync(
        Guid id, HelpdeskDbContext db, IFileStorage storage, ICurrentUser currentUser,
        ITenantContext tenant, CancellationToken ct)
    {
        tenant.SetBypass(true);
        var run = await db.BackupRuns.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (run is null) { tenant.SetBypass(false); return TypedResults.NotFound(); }

        if (run.Status == BackupStatus.Running)
            { tenant.SetBypass(false); return TypedResults.Problem("El respaldo aún se está generando.", statusCode: 409); }

        if (!string.IsNullOrWhiteSpace(run.StoragePath))
            await storage.DeleteAsync(run.StoragePath, ct);

        run.StoragePath = null;
        run.DeletedAt = DateTimeOffset.UtcNow;

        db.AuditLogs.Add(new AuditLog
        {
            UserId = currentUser.UserId,
            UserName = currentUser.FullName,
            Action = "backup.delete",
            EntityType = nameof(BackupRun),
            EntityId = run.Id,
            IpAddress = currentUser.IpAddress,
        });

        await db.SaveChangesAsync(ct);
        tenant.SetBypass(false);
        return TypedResults.NoContent();
    }

    private static object Project(BackupRun r) => new
    {
        r.Id,
        status = r.Status.ToString(),
        r.FileName,
        r.StartedAt,
        r.FinishedAt,
        r.SizeBytes,
        r.TableCount,
        r.IsEncrypted,
        r.Error,
        r.RequestedByName,
        available = r.Status == BackupStatus.Completed && r.StoragePath != null && r.DeletedAt == null,
        r.DeletedAt,
    };
}
