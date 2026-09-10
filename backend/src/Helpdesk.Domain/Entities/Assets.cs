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

    public string? Location { get; set; }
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
/// Tenencia de un equipo por parte de un empleado. Se abre con un acta de entrega
/// y se cierra con un acta de devolución; el histórico completo son las filas de esta tabla.
/// </summary>
public class AssetAssignment : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Guid AssetId { get; set; }
    public Asset Asset { get; set; } = null!;
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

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
