using Amazon.S3;
using Amazon.S3.Model;
using Helpdesk.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Helpdesk.Infrastructure.Services;

/// <summary>
/// Guarda los archivos en un bucket de S3. Las rutas relativas que van a la base son las mismas
/// que con el disco local; el prefijo del bucket se antepone sólo al hablar con AWS, así que se
/// puede cambiar de proveedor sin tocar un solo registro.
/// </summary>
public class S3FileStorage : IFileStorage
{
    private readonly IAmazonS3 _client;
    private readonly S3Options _options;
    private readonly ILogger<S3FileStorage> _logger;

    public S3FileStorage(IAmazonS3 client, IOptions<StorageOptions> storage, ILogger<S3FileStorage> logger)
    {
        _client = client;
        _options = storage.Value.S3;
        _logger = logger;

        if (string.IsNullOrWhiteSpace(_options.Bucket))
            throw new InvalidOperationException("Falta Storage:S3:Bucket para usar el almacenamiento en S3.");
    }

    public string ProviderName => $"S3 s3://{_options.Bucket}/{_options.KeyPrefix}";

    public async Task<string> SaveAsync(Stream content, string relativeFolder, string fileName, CancellationToken ct = default)
    {
        var relativePath = BuildRelativePath(relativeFolder, fileName);
        await PutAsync(relativePath, content, ct);
        return relativePath;
    }

    public async Task<string> SaveBytesAsync(byte[] content, string relativeFolder, string fileName, CancellationToken ct = default)
    {
        var relativePath = BuildRelativePath(relativeFolder, fileName);
        using var stream = new MemoryStream(content);
        await PutAsync(relativePath, stream, ct);
        return relativePath;
    }

    public async Task<Stream?> TryOpenReadAsync(string relativePath, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.GetObjectAsync(_options.Bucket, ToKey(relativePath), ct);

            // El objeto se copia a memoria: la respuesta de S3 mantiene la conexión abierta y aquí
            // el archivo se entrega a ASP.NET, que la cerraría antes de terminar de escribirla.
            var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, ct);
            buffer.Position = 0;
            return buffer;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<bool> ExistsAsync(string relativePath, CancellationToken ct = default)
    {
        try
        {
            await _client.GetObjectMetadataAsync(_options.Bucket, ToKey(relativePath), ct);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    public async Task DeleteAsync(string relativePath, CancellationToken ct = default)
    {
        try
        {
            await _client.DeleteObjectAsync(_options.Bucket, ToKey(relativePath), ct);
        }
        catch (AmazonS3Exception ex)
        {
            // Borrar es una limpieza: que falle no debe tumbar la operación que la disparó.
            _logger.LogWarning(ex, "No se pudo borrar {Key} de S3", ToKey(relativePath));
        }
    }

    private async Task PutAsync(string relativePath, Stream content, CancellationToken ct)
    {
        var request = new PutObjectRequest
        {
            BucketName = _options.Bucket,
            Key = ToKey(relativePath),
            InputStream = content,
            ContentType = GuessContentType(relativePath),
            // Los archivos son privados: actas firmadas, rúbricas y adjuntos de tickets.
            // Se sirven a través de la API, que verifica la sesión y la empresa.
            DisablePayloadSigning = false,
        };

        await _client.PutObjectAsync(request, ct);
    }

    /// <summary>
    /// La ruta relativa que se guarda en base usa el separador del sistema; en S3 siempre es «/».
    /// El prefijo del bucket se añade aquí y nunca se persiste, para poder moverlo después.
    /// </summary>
    private string ToKey(string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        var prefix = _options.KeyPrefix.Trim('/');
        return string.IsNullOrEmpty(prefix) ? normalized : $"{prefix}/{normalized}";
    }

    private static string BuildRelativePath(string relativeFolder, string fileName) =>
        $"{relativeFolder.Replace('\\', '/').Trim('/')}/{StorageNaming.UniqueFileName(fileName)}";

    private static string GuessContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".svg" => "image/svg+xml",
        ".txt" or ".log" => "text/plain; charset=utf-8",
        ".csv" => "text/csv; charset=utf-8",
        ".json" => "application/json",
        ".zip" => "application/zip",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        _ => "application/octet-stream",
    };
}
