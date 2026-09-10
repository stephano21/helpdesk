using Helpdesk.Domain.Common;

namespace Helpdesk.Domain.Entities;

/// <summary>
/// Firma guardada del departamento de TI. Quien entrega equipos firma todas las actas, así que
/// su rúbrica se registra una vez y luego se elige de una lista en vez de volver a dibujarla.
/// </summary>
public class SavedSignature : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;

    /// <summary>Nombre de quien firma, tal como debe imprimirse en el acta.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>Cargo, p. ej. "Jefe de Sistemas".</summary>
    public string? Position { get; set; }

    /// <summary>PNG con la rúbrica, en el almacén de archivos.</summary>
    public string ImagePath { get; set; } = string.Empty;

    /// <summary>La que se ofrece primero y se aplica al emitir un acta de entrega.</summary>
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Usuario dueño de la firma; sólo él o un administrador pueden borrarla.</summary>
    public Guid? OwnerUserId { get; set; }
    public User? OwnerUser { get; set; }

    public DateTimeOffset? LastUsedAt { get; set; }
    public int TimesUsed { get; set; }
}
