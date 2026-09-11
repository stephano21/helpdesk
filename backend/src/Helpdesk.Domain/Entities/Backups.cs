using Helpdesk.Domain.Common;
using Helpdesk.Domain.Enums;

namespace Helpdesk.Domain.Entities;

/// <summary>
/// Un respaldo de la base, pedido desde el sistema y guardado en el almacén configurado.
/// No pertenece a una empresa: el volcado incluye a todas, por eso sólo lo ve el superadmin.
/// </summary>
public class BackupRun : BaseEntity, ISoftDeletable
{
    public BackupStatus Status { get; set; } = BackupStatus.Running;

    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>Nombre con que se descarga: custodia-2026-09-11_0930.dump.</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>Ruta dentro del almacén. Vacía mientras corre o si falló.</summary>
    public string? StoragePath { get; set; }

    /// <summary>Tamaño del archivo tal como quedó guardado, ya cifrado.</summary>
    public long? SizeBytes { get; set; }

    /// <summary>Tablas con datos que trae el volcado; sirve para ver de un vistazo si está completo.</summary>
    public int? TableCount { get; set; }

    /// <summary>
    /// El archivo guardado va cifrado con la clave del sistema. Importa porque el bucket es de
    /// lectura pública: sin la clave, el objeto no sirve de nada a quien dé con la URL.
    /// </summary>
    public bool IsEncrypted { get; set; } = true;

    public string? Error { get; set; }

    public Guid? RequestedByUserId { get; set; }
    public string? RequestedByName { get; set; }

    /// <summary>Se marca al retirar el respaldo; el archivo del almacén sí se borra.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}
