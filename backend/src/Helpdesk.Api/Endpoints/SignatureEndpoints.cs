using Helpdesk.Api.Auth;
using Helpdesk.Api.Common;
using Helpdesk.Domain.Entities;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

/// <summary>
/// Firmas guardadas del departamento de TI. Se registran una vez y se eligen al firmar un acta,
/// en vez de volver a dibujar la misma rúbrica en cada entrega.
/// </summary>
public static class SignatureEndpoints
{
    private const int MaxSignatureBytes = 2 * 1024 * 1024;

    public static void MapSignatureEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/signatures").WithTags("Firmas").RequireAuthorization(Policies.Technician);

        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}/image", GetImageAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPost("/{id:guid}/default", SetDefaultAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(HelpdeskDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.SavedSignatures.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderByDescending(s => s.IsDefault).ThenBy(s => s.Name)
            .Select(s => new SavedSignatureDto(
                s.Id, s.Name, s.Position, s.IsDefault, s.TimesUsed, s.LastUsedAt, s.CreatedAt))
            .ToListAsync(ct));

    private static async Task<IResult> GetImageAsync(Guid id, HelpdeskDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var signature = await db.SavedSignatures.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (signature is null) return TypedResults.NotFound();

        var stream = await storage.TryOpenReadAsync(signature.ImagePath, ct);
        return stream is null ? TypedResults.NotFound() : TypedResults.File(stream, "image/png");
    }

    /// <summary>La rúbrica llega como data URL PNG, ya sea dibujada en pantalla o escaneada.</summary>
    private static async Task<IResult> CreateAsync(
        SaveSignatureRequest request, HttpContext http, HelpdeskDbContext db,
        IFileStorage storage, ISignatureImageProcessor processor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return TypedResults.Problem("Indique el nombre de quien firma.", statusCode: 400);

        if (!TryDecodePng(request.ImagePngBase64, out var png, out var error))
            return TypedResults.Problem(error, statusCode: 400);

        var companyId = http.User.CompanyId();
        var folder = Path.Combine("firmas", companyId.ToString());
        var path = await storage.SaveBytesAsync(processor.Normalize(png), folder, $"{Slug(request.Name)}.png", ct);

        var isFirst = !await db.SavedSignatures.AnyAsync(s => s.IsActive, ct);
        var signature = new SavedSignature
        {
            CompanyId = companyId,
            Name = request.Name.Trim(),
            Position = request.Position?.Trim(),
            ImagePath = path,
            OwnerUserId = http.User.UserId(),
            // La primera firma que se registra queda como predeterminada; si no, nadie lo sería.
            IsDefault = request.IsDefault || isFirst
        };

        if (signature.IsDefault) await ClearDefaultAsync(db, ct);
        db.SavedSignatures.Add(signature);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/signatures/{signature.Id}", new { signature.Id });
    }

    private static async Task<IResult> UpdateAsync(
        Guid id, SaveSignatureRequest request, HelpdeskDbContext db,
        IFileStorage storage, ISignatureImageProcessor processor, CancellationToken ct)
    {
        var signature = await db.SavedSignatures.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (signature is null) return TypedResults.NotFound();

        signature.Name = request.Name.Trim();
        signature.Position = request.Position?.Trim();

        // Imagen vacía = conservar la actual; sólo se reemplaza si mandaron una nueva.
        if (!string.IsNullOrWhiteSpace(request.ImagePngBase64))
        {
            if (!TryDecodePng(request.ImagePngBase64, out var png, out var error))
                return TypedResults.Problem(error, statusCode: 400);

            await storage.DeleteAsync(signature.ImagePath, ct);
            signature.ImagePath = await storage.SaveBytesAsync(
                processor.Normalize(png), Path.Combine("firmas", signature.CompanyId.ToString()),
                $"{Slug(request.Name)}.png", ct);
        }

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> SetDefaultAsync(
        Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var signature = await db.SavedSignatures.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (signature is null) return TypedResults.NotFound();

        await ClearDefaultAsync(db, ct);
        signature.IsDefault = true;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Baja lógica: la imagen se conserva porque las actas ya emitidas guardan su propia copia,
    /// pero la firma deja de ofrecerse para nuevas actas.
    /// </summary>
    private static async Task<IResult> DeleteAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var signature = await db.SavedSignatures.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (signature is null) return TypedResults.NotFound();

        signature.IsActive = false;
        signature.IsDefault = false;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>Sólo una firma puede ser la predeterminada de la empresa (el filtro global ya acota).</summary>
    private static async Task ClearDefaultAsync(HelpdeskDbContext db, CancellationToken ct)
    {
        var current = await db.SavedSignatures.Where(s => s.IsDefault).ToListAsync(ct);
        foreach (var signature in current) signature.IsDefault = false;
    }

    internal static bool TryDecodePng(string? dataUrl, out byte[] png, out string error)
    {
        png = [];
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(dataUrl))
        {
            error = "La firma está vacía.";
            return false;
        }

        var payload = dataUrl;
        var separator = payload.IndexOf(',');
        if (payload.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && separator > 0)
            payload = payload[(separator + 1)..];

        try { png = Convert.FromBase64String(payload); }
        catch (FormatException)
        {
            error = "La firma no es una imagen PNG válida.";
            return false;
        }

        if (png.Length == 0 || png.Length > MaxSignatureBytes)
        {
            error = "La firma está vacía o supera los 2 MB.";
            return false;
        }

        return true;
    }

    private static string Slug(string value)
    {
        var chars = value.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();
        return new string(chars).Trim('-');
    }
}

public record SavedSignatureDto(
    Guid Id, string Name, string? Position, bool IsDefault, int TimesUsed,
    DateTimeOffset? LastUsedAt, DateTimeOffset CreatedAt);

public record SaveSignatureRequest(string Name, string? Position, string? ImagePngBase64, bool IsDefault = false);
