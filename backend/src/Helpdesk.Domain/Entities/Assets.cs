using Helpdesk.Domain.Common;
using Helpdesk.Domain.Enums;

namespace Helpdesk.Domain.Entities;

/// <summary>Catálogo compartido de tipos de equipo (Laptop, Teclado, Monitor...). Alimenta la columna TIPO del acta.</summary>
public class AssetCategory : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Icon { get; set; }
    /// <summary>Si es true, el número de serie es obligatorio al registrar el equipo.</summary>
    public bool RequiresSerial { get; set; } = true;
    /// <summary>Si es true, se piden capacidad de almacenamiento y características técnicas.</summary>
    public bool TracksSpecs { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Un equipo individual del inventario de una empresa.</summary>
public class Asset : BaseEntity, ICompanyScoped, ISoftDeletable
{
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;

    /// <summary>Etiqueta/código interno único dentro de la empresa (p. ej. IC-LAP-0007).</summary>
    public string AssetTag { get; set; } = string.Empty;

    public Guid CategoryId { get; set; }
    public AssetCategory Category { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string? Brand { get; set; }
    public string? Model { get; set; }
    /// <summary>Columna SERIE del acta.</summary>
    public string? SerialNumber { get; set; }
    /// <summary>Columna CARACTERÍSTICAS del acta (p. ej. "Core i7 12va, 16GB RAM").</summary>
    public string? Characteristics { get; set; }
    /// <summary>Columna ALMACENAMIENTO del acta (p. ej. "SSD 512GB").</summary>
    public string? Storage { get; set; }
    public string? MacAddress { get; set; }
    public string? ImeiOrPhoneNumber { get; set; }

    public AssetCondition Condition { get; set; } = AssetCondition.Good;
    public AssetStatus Status { get; set; } = AssetStatus.Available;

    public DateOnly? PurchaseDate { get; set; }
    public decimal? PurchaseCost { get; set; }
    public string Currency { get; set; } = "USD";
    public string? SupplierName { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateOnly? WarrantyUntil { get; set; }

    /// <summary>
    /// Dónde está físicamente el equipo. Es un dato de referencia y se puede corregir en la ficha
    /// en cualquier momento; la custodia —quién responde por él— la lleva
    /// <see cref="CurrentAssignment"/>, que es otra cosa: una laptop guardada en la bodega de TI
    /// no la custodia la bodega, sencillamente está ahí.
    /// </summary>
    public Guid? LocationId { get; set; }
    public Location? Location { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>Asignación vigente, si el equipo está en poder de alguien.</summary>
    public Guid? CurrentAssignmentId { get; set; }
    public AssetAssignment? CurrentAssignment { get; set; }

    public ICollection<AssetAssignment> Assignments { get; set; } = [];
    public ICollection<AssetEvent> Events { get; set; } = [];
}

/// <summary>
/// Tenencia de un equipo. El custodio es una persona —que firma y responde a título personal— o
/// una <see cref="Entities.Location"/> de la oficina —el equipo queda en servicio ahí y responde
/// el área—. Va uno de los dos, nunca ambos ni ninguno; la base lo obliga con un CHECK.
///
/// Se abre con una entrega o una puesta en servicio y se cierra con una devolución o un retiro de
/// servicio; el histórico completo son las filas de esta tabla.
/// </summary>
public class AssetAssignment : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Guid AssetId { get; set; }
    public Asset Asset { get; set; } = null!;

    /// <summary>Persona que tiene el equipo. Null cuando la custodia es de un área.</summary>
    public Guid? EmployeeId { get; set; }
    public Employee? Employee { get; set; }

    /// <summary>Ubicación donde el equipo está en servicio. Null cuando lo custodia una persona.</summary>
    public Guid? LocationId { get; set; }
    public Location? Location { get; set; }

    /// <summary>
    /// Quién respondía por el área en el momento de abrir la tenencia. Se congela aquí porque el
    /// responsable de la ubicación cambia con el tiempo y la pregunta que hay que poder contestar
    /// es a quién se le pidió cuenta entonces, no quién manda hoy.
    /// </summary>
    public Guid? ResponsibleEmployeeId { get; set; }
    public Employee? ResponsibleEmployee { get; set; }

    public DateTimeOffset AssignedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpectedReturnAt { get; set; }
    public DateTimeOffset? ReturnedAt { get; set; }

    public AssetCondition ConditionOnDelivery { get; set; } = AssetCondition.Good;
    public AssetCondition? ConditionOnReturn { get; set; }

    public AssignmentStatus Status { get; set; } = AssignmentStatus.Active;
    public string? Notes { get; set; }
    public string? ReturnNotes { get; set; }

    public Guid? DeliveryActaId { get; set; }
    public Acta? DeliveryActa { get; set; }
    public Guid? ReturnActaId { get; set; }
    public Acta? ReturnActa { get; set; }

    /// <summary>Qué clase de custodio tiene esta tenencia. Se deduce de cuál de los dos vínculos está puesto.</summary>
    public CustodyKind Kind => LocationId is not null ? CustodyKind.Location : CustodyKind.Employee;
}

/// <summary>Bitácora inmutable por equipo: quién lo tuvo, cambios de estado, actas y tickets.</summary>
public class AssetEvent : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Guid AssetId { get; set; }
    public Asset Asset { get; set; } = null!;
    public AssetEventType Type { get; set; }
    public string Description { get; set; } = string.Empty;
    /// <summary>JSON con datos adicionales del evento.</summary>
    public string? Data { get; set; }
    public Guid? EmployeeId { get; set; }
    public Guid? ActaId { get; set; }
    public Guid? TicketId { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public string? PerformedBy { get; set; }
}
