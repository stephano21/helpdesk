using System.Globalization;
using System.Text;
using Helpdesk.Domain.Entities;
using Helpdesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Infrastructure.Services;

/// <summary>
/// Mantiene coherente el árbol del inventario digital: la ruta completa de cada nodo, su
/// profundidad y el texto de búsqueda. Son datos derivados, así que se recalculan aquí en vez de
/// confiar en que cada punto de escritura se acuerde.
/// </summary>
public interface IDigitalAssetService
{
    /// <summary>Recalcula ruta, profundidad y texto de búsqueda del nodo y de toda su rama.</summary>
    Task RefreshBranchAsync(Guid assetId, CancellationToken ct = default);

    /// <summary>Cambia el padre de un nodo validando que no se forme un ciclo.</summary>
    Task MoveAsync(Guid assetId, Guid? newParentId, CancellationToken ct = default);

    /// <summary>Ancestros del nodo, de la raíz hacia abajo, para las migas de pan.</summary>
    Task<IReadOnlyList<DigitalAsset>> GetAncestorsAsync(Guid assetId, CancellationToken ct = default);

    /// <summary>Normaliza un texto a minúsculas y sin tildes, como se guarda en SearchText.</summary>
    static string Normalize(string? text) =>
        text is null
            ? string.Empty
            : new string(text.Normalize(NormalizationForm.FormD)
                    .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    .ToArray())
                .Normalize(NormalizationForm.FormC)
                .ToLowerInvariant()
                .Trim();
}

public class DigitalAssetService(HelpdeskDbContext db) : IDigitalAssetService
{
    private const string Separator = " / ";

    /// <summary>Tope de profundidad: protege de jerarquías absurdas y de datos corruptos en bucle.</summary>
    private const int MaxDepth = 12;

    public async Task RefreshBranchAsync(Guid assetId, CancellationToken ct = default)
    {
        var asset = await db.DigitalAssets
            .Include(a => a.Type)
            .FirstOrDefaultAsync(a => a.Id == assetId, ct)
            ?? throw new InvalidOperationException("El nodo no existe.");

        var parent = asset.ParentId is { } parentId
            ? await db.DigitalAssets.FirstOrDefaultAsync(a => a.Id == parentId, ct)
            : null;

        ApplyDerivedFields(asset, parent);
        await RefreshDescendantsAsync(asset, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task MoveAsync(Guid assetId, Guid? newParentId, CancellationToken ct = default)
    {
        var asset = await db.DigitalAssets.Include(a => a.Type).FirstOrDefaultAsync(a => a.Id == assetId, ct)
            ?? throw new InvalidOperationException("El nodo no existe.");

        if (newParentId == assetId)
            throw new InvalidOperationException("Un nodo no puede colgar de sí mismo.");

        DigitalAsset? parent = null;
        if (newParentId is { } parentId)
        {
            parent = await db.DigitalAssets.FirstOrDefaultAsync(a => a.Id == parentId, ct)
                ?? throw new InvalidOperationException("El nodo destino no existe.");

            // Mover un nodo dentro de su propia rama dejaría un ciclo y perdería el subárbol.
            var descendants = await GetDescendantIdsAsync(assetId, ct);
            if (descendants.Contains(parentId))
                throw new InvalidOperationException(
                    "No se puede mover un nodo dentro de una de sus propias ramas.");

            if (parent.Depth + 1 > MaxDepth)
                throw new InvalidOperationException($"La jerarquía no admite más de {MaxDepth} niveles.");
        }

        asset.ParentId = newParentId;
        ApplyDerivedFields(asset, parent);
        await RefreshDescendantsAsync(asset, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<DigitalAsset>> GetAncestorsAsync(Guid assetId, CancellationToken ct = default)
    {
        var ancestors = new List<DigitalAsset>();
        // Se incluye el tipo: las migas de pan lo muestran junto al nombre de cada nivel.
        var current = await db.DigitalAssets.AsNoTracking().Include(a => a.Type)
            .FirstOrDefaultAsync(a => a.Id == assetId, ct);

        for (var guard = 0; current?.ParentId is { } parentId && guard < MaxDepth; guard++)
        {
            current = await db.DigitalAssets.AsNoTracking().Include(a => a.Type)
                .FirstOrDefaultAsync(a => a.Id == parentId, ct);
            if (current is null) break;
            ancestors.Insert(0, current);
        }

        return ancestors;
    }

    /// <summary>
    /// Recalcula la rama entera en memoria a partir de los hijos ya cargados desde la base.
    /// Se hace en una sola consulta por empresa en vez de una por nivel.
    /// </summary>
    private async Task RefreshDescendantsAsync(DigitalAsset root, CancellationToken ct)
    {
        var all = await db.DigitalAssets
            .Include(a => a.Type)
            .Where(a => a.CompanyId == root.CompanyId)
            .ToListAsync(ct);

        var byParent = all
            .Where(a => a.ParentId is not null)
            .GroupBy(a => a.ParentId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        var pending = new Queue<DigitalAsset>();
        pending.Enqueue(root);

        while (pending.Count > 0)
        {
            var parent = pending.Dequeue();
            if (!byParent.TryGetValue(parent.Id, out var children)) continue;

            foreach (var child in children)
            {
                ApplyDerivedFields(child, parent);
                pending.Enqueue(child);
            }
        }
    }

    private static void ApplyDerivedFields(DigitalAsset asset, DigitalAsset? parent)
    {
        asset.Depth = parent is null ? 0 : parent.Depth + 1;
        asset.Path = parent is null ? asset.Name : $"{parent.Path}{Separator}{asset.Name}";
        asset.SearchText = BuildSearchText(asset);
    }

    /// <summary>
    /// Junta en un solo campo todo por lo que alguien podría buscar: el nombre, el identificador
    /// del proveedor, la URL, la región, las notas y la ruta completa. Así, buscar «tienda»
    /// encuentra el sitio, y buscar «us-east-1» encuentra todo lo que cuelga de esa región.
    /// </summary>
    private static string BuildSearchText(DigitalAsset asset)
    {
        var parts = new[]
        {
            asset.Name, asset.Identifier, asset.Url, asset.Provider, asset.Region,
            asset.Notes, asset.Path, asset.Type?.Name, asset.Attributes,
        };

        var joined = string.Join(' ', parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        var normalized = IDigitalAssetService.Normalize(joined);
        return normalized.Length > 4000 ? normalized[..4000] : normalized;
    }

    private async Task<HashSet<Guid>> GetDescendantIdsAsync(Guid rootId, CancellationToken ct)
    {
        var edges = await db.DigitalAssets
            .Where(a => a.ParentId != null)
            .Select(a => new { a.Id, ParentId = a.ParentId!.Value })
            .ToListAsync(ct);

        var byParent = edges.GroupBy(e => e.ParentId).ToDictionary(g => g.Key, g => g.Select(e => e.Id).ToList());
        var result = new HashSet<Guid>();
        var pending = new Queue<Guid>();
        pending.Enqueue(rootId);

        while (pending.Count > 0)
        {
            var current = pending.Dequeue();
            if (!byParent.TryGetValue(current, out var children)) continue;

            foreach (var child in children)
                if (result.Add(child)) pending.Enqueue(child);
        }

        return result;
    }
}
