using Helpdesk.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Helpdesk.Infrastructure.Services;

/// <summary>
/// Almacén de los archivos del sistema: PDF de actas, firmas, logos y adjuntos de tickets.
/// Las rutas que se guardan en base son relativas al almacén, de modo que cambiar de disco local
/// a S3 (o al revés) no invalida ningún registro.
///
/// Todo es asíncrono a propósito: contra S3 cada operación es una llamada de red, y bloquear un
/// hilo del servidor esperándola degrada toda la aplicación bajo carga.
/// </summary>
public interface IFileStorage
{
    Task<string> SaveAsync(Stream content, string relativeFolder, string fileName, CancellationToken ct = default);
    Task<string> SaveBytesAsync(byte[] content, string relativeFolder, string fileName, CancellationToken ct = default);

    /// <summary>
    /// Abre el archivo, o devuelve null si no existe. Se prefiere a comprobar y luego abrir:
    /// contra S3 eso serían dos viajes de red para lo mismo.
    /// </summary>
    Task<Stream?> TryOpenReadAsync(string relativePath, CancellationToken ct = default);

    Task<bool> ExistsAsync(string relativePath, CancellationToken ct = default);
    Task DeleteAsync(string relativePath, CancellationToken ct = default);

    /// <summary>Nombre del proveedor activo, para diagnóstico.</summary>
    string ProviderName { get; }
}

/// <summary>Almacena en el disco del contenedor, sobre un volumen de Docker.</summary>
public class LocalFileStorage(IOptions<StorageOptions> options) : IFileStorage
{
    private readonly string _root = options.Value.RootPath;

    public string ProviderName => $"disco local ({_root})";

    public async Task<string> SaveAsync(Stream content, string relativeFolder, string fileName, CancellationToken ct = default)
    {
        var (relativePath, absolutePath) = BuildPath(relativeFolder, fileName);
        await using var file = File.Create(absolutePath);
        await content.CopyToAsync(file, ct);
        return relativePath;
    }

    public async Task<string> SaveBytesAsync(byte[] content, string relativeFolder, string fileName, CancellationToken ct = default)
    {
        var (relativePath, absolutePath) = BuildPath(relativeFolder, fileName);
        await File.WriteAllBytesAsync(absolutePath, content, ct);
        return relativePath;
    }

    public Task<Stream?> TryOpenReadAsync(string relativePath, CancellationToken ct = default)
    {
        var path = GetAbsolutePath(relativePath);
        return Task.FromResult<Stream?>(File.Exists(path) ? File.OpenRead(path) : null);
    }

    public Task<bool> ExistsAsync(string relativePath, CancellationToken ct = default) =>
        Task.FromResult(File.Exists(GetAbsolutePath(relativePath)));

    public Task DeleteAsync(string relativePath, CancellationToken ct = default)
    {
        var path = GetAbsolutePath(relativePath);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    /// <summary>Resuelve la ruta y verifica que no escape de la raíz de almacenamiento.</summary>
    public string GetAbsolutePath(string relativePath)
    {
        var combined = Path.GetFullPath(Path.Combine(_root, relativePath));
        var root = Path.GetFullPath(_root);
        if (!combined.StartsWith(root, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Ruta de archivo fuera del almacenamiento permitido.");
        return combined;
    }

    private (string Relative, string Absolute) BuildPath(string relativeFolder, string fileName)
    {
        var relativePath = Path.Combine(relativeFolder, StorageNaming.UniqueFileName(fileName));
        var absolutePath = GetAbsolutePath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
        return (relativePath, absolutePath);
    }
}

/// <summary>Reglas de nombrado compartidas por los dos proveedores.</summary>
public static class StorageNaming
{
    /// <summary>
    /// Antepone un identificador único al nombre original: dos actas del mismo número o dos
    /// adjuntos llamados «factura.pdf» no deben pisarse.
    /// </summary>
    public static string UniqueFileName(string fileName) =>
        $"{Guid.CreateVersion7():N}_{Sanitize(fileName)}";

    public static string Sanitize(string fileName)
    {
        var name = Path.GetFileName(fileName);
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Length > 120 ? name[^120..] : name;
    }
}
