namespace Helpdesk.Infrastructure.Options;

public class JwtOptions
{
    public const string SectionName = "Jwt";
    public string Issuer { get; set; } = "helpdesk-api";
    public string Audience { get; set; } = "helpdesk-web";
    /// <summary>Clave HMAC. En producción se inyecta por variable de entorno Jwt__Key.</summary>
    public string Key { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 60;
    public int RefreshTokenDays { get; set; } = 14;
}

/// <summary>Dónde viven los archivos del sistema.</summary>
public enum StorageProvider
{
    /// <summary>Disco del contenedor, sobre un volumen de Docker.</summary>
    Local = 0,
    /// <summary>Bucket de Amazon S3.</summary>
    S3 = 1
}

public class StorageOptions
{
    public const string SectionName = "Storage";

    public StorageProvider Provider { get; set; } = StorageProvider.Local;

    /// <summary>Carpeta raíz de archivos cuando el proveedor es local (volumen en Docker).</summary>
    public string RootPath { get; set; } = "/app/storage";

    public S3Options S3 { get; set; } = new();
    public long MaxUploadBytes { get; set; } = 20 * 1024 * 1024;
    public string[] AllowedExtensions { get; set; } =
        [".pdf", ".png", ".jpg", ".jpeg", ".webp", ".gif", ".txt", ".csv", ".xlsx", ".docx", ".zip", ".log"];
}

public class S3Options
{
    public string Bucket { get; set; } = string.Empty;
    public string Region { get; set; } = "us-east-1";

    /// <summary>
    /// Carpeta dentro del bucket bajo la que vive todo lo del sistema. Se antepone al hablar con
    /// AWS y no se guarda en base, así que se puede cambiar moviendo los objetos.
    /// </summary>
    public string KeyPrefix { get; set; } = "Helpdesk";

    /// <summary>
    /// Credenciales. Si se dejan vacías se usa la cadena por defecto del SDK (rol de la instancia,
    /// perfil local o variables de entorno de AWS), que es preferible en producción.
    /// </summary>
    public string? AccessKeyId { get; set; }
    public string? SecretAccessKey { get; set; }

    /// <summary>Endpoint alternativo para almacenes compatibles con S3 (MinIO, R2). Vacío usa AWS.</summary>
    public string? ServiceUrl { get; set; }
}

public class AppOptions
{
    public const string SectionName = "App";
    /// <summary>URL pública del frontend, usada en los correos y enlaces de los webhooks.</summary>
    public string PublicWebUrl { get; set; } = "http://localhost:5173";
    /// <summary>URL pública de la API, usada para armar los endpoints de webhook de chat.</summary>
    public string PublicApiUrl { get; set; } = "http://localhost:8080";
    /// <summary>Clave de 32 bytes en base64 para cifrar credenciales de integraciones.</summary>
    public string EncryptionKey { get; set; } = string.Empty;
    public bool SeedDemoData { get; set; } = true;
    public string DefaultCulture { get; set; } = "es-EC";
}
