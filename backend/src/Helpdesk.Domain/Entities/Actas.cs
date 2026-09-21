using Helpdesk.Domain.Common;
using Helpdesk.Domain.Enums;

namespace Helpdesk.Domain.Entities;

/// <summary>
/// Acta de entrega (ACT-xx-000-001) o de devolución (DEV-xx-000-001).
/// Los ítems se guardan como fotografía del equipo en el momento de emitirla, para que
/// el PDF siga siendo fiel aunque el inventario cambie después.
/// </summary>
public class Acta : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;

    public ActaType Type { get; set; }
    /// <summary>Número completo impreso: ACT-IC-000-001.</summary>
    public string Number { get; set; } = string.Empty;
    /// <summary>Correlativo dentro de la empresa y tipo.</summary>
    public int Sequence { get; set; }

    public string City { get; set; } = "Guayaquil";
    public DateOnly ActaDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    // Quien entrega
    public string EmitterName { get; set; } = string.Empty;
    public string? EmitterPosition { get; set; }
    public Guid? EmitterEmployeeId { get; set; }
    public Employee? EmitterEmployee { get; set; }

    // Quien recibe
    public string ReceiverName { get; set; } = string.Empty;
    public string? ReceiverPosition { get; set; }
    public Guid? ReceiverEmployeeId { get; set; }
    public Employee? ReceiverEmployee { get; set; }

    /// <summary>
    /// Ubicación por la que se firma, cuando el acta formaliza una custodia de área. El nombre se
    /// congela aparte porque la ubicación puede renombrarse y el papel firmado no cambia.
    /// </summary>
    public Guid? LocationId { get; set; }
    public Location? Location { get; set; }
    public string? LocationName { get; set; }

    public string? Observations { get; set; }
    /// <summary>Texto de la declaración congelado al emitir (la plantilla de la empresa puede cambiar luego).</summary>
    public string DeclarationText { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Acta anulada a la que ésta sustituye. Corregir un acta emitida no es editarla —es un
    /// documento numerado, no un registro—: se anula y se emite otra, y este vínculo deja dicho
    /// cuál reemplaza a cuál. Sólo se guarda este sentido; el contrario es una consulta, para que
    /// no puedan contradecirse.
    /// </summary>
    public Guid? ReplacesActaId { get; set; }
    public Acta? ReplacesActa { get; set; }

    public ActaStatus Status { get; set; } = ActaStatus.Draft;
    public DateTimeOffset? IssuedAt { get; set; }

    /// <summary>
    /// Acta anterior al sistema, cargada para completar el histórico. Su número y su fecha los
    /// escribe quien la carga, y el documento válido es el escaneo del original firmado en papel.
    /// </summary>
    public bool IsLegacy { get; set; }

    /// <summary>PDF generado por el sistema.</summary>
    public string? PdfPath { get; set; }
    /// <summary>PDF/imagen del acta firmada físicamente y escaneada.</summary>
    public string? SignedScanPath { get; set; }

    /// <summary>Firma manuscrita capturada en pantalla (PNG en disco).</summary>
    public string? EmitterSignaturePath { get; set; }
    public string? ReceiverSignaturePath { get; set; }
    public DateTimeOffset? EmitterSignedAt { get; set; }
    public DateTimeOffset? ReceiverSignedAt { get; set; }
    public string? VoidReason { get; set; }

    public ICollection<ActaItem> Items { get; set; } = [];

    /// <summary>true cuando ambas partes firmaron en pantalla o se cargó el escaneo firmado.</summary>
    public bool IsFullySigned =>
        SignedScanPath is not null || (EmitterSignedAt is not null && ReceiverSignedAt is not null);
}

/// <summary>Fila de la tabla de equipos del acta. Copia los datos del equipo al momento de emitir.</summary>
public class ActaItem : BaseEntity
{
    public Guid ActaId { get; set; }
    public Acta Acta { get; set; } = null!;

    /// <summary>Equipo del inventario. Puede ser null para líneas manuales (accesorios sin ficha).</summary>
    public Guid? AssetId { get; set; }
    public Asset? Asset { get; set; }
    public Guid? AssignmentId { get; set; }

    public int LineNumber { get; set; }
    public string EmitterLabel { get; set; } = string.Empty;
    public string ReceiverLabel { get; set; } = string.Empty;
    /// <summary>Columna TIPO.</summary>
    public string AssetType { get; set; } = string.Empty;
    public string? Characteristics { get; set; }
    public string? Storage { get; set; }
    public string? SerialNumber { get; set; }
    /// <summary>Columna ESTADO, en texto ya traducido.</summary>
    public string Condition { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public string? AssetTag { get; set; }
}

/// <summary>Correlativo por empresa y tipo de acta. Se incrementa con bloqueo de fila.</summary>
public class NumberSequence : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    /// <summary>Discriminador: "acta:Delivery", "acta:Return", "ticket:2026".</summary>
    public string Scope { get; set; } = string.Empty;
    public int LastValue { get; set; }
}
