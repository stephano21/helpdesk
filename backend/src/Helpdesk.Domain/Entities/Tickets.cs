using Helpdesk.Domain.Common;
using Helpdesk.Domain.Enums;

namespace Helpdesk.Domain.Entities;

/// <summary>Cola/categoría de soporte con su SLA y responsable por defecto.</summary>
public class TicketCategory : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Color { get; set; }
    public TicketPriority DefaultPriority { get; set; } = TicketPriority.Medium;
    public Guid? DefaultAssigneeUserId { get; set; }
    public Guid? SlaPolicyId { get; set; }
    public SlaPolicy? SlaPolicy { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Tiempos comprometidos de primera respuesta y resolución, por prioridad.</summary>
public class SlaPolicy : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public TicketPriority Priority { get; set; } = TicketPriority.Medium;
    public int FirstResponseMinutes { get; set; } = 240;
    public int ResolutionMinutes { get; set; } = 1440;
    /// <summary>Si es true, el reloj sólo corre en horario laboral.</summary>
    public bool BusinessHoursOnly { get; set; } = true;
    public TimeOnly BusinessStart { get; set; } = new(8, 30);
    public TimeOnly BusinessEnd { get; set; } = new(17, 30);
    /// <summary>Días laborables como CSV de DayOfWeek: "1,2,3,4,5".</summary>
    public string BusinessDays { get; set; } = "1,2,3,4,5";
    public bool IsActive { get; set; } = true;
    public bool IsDefault { get; set; }
}

/// <summary>Ticket de soporte. Puede venir de cualquier canal y estar ligado a un equipo del inventario.</summary>
public class Ticket : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;

    /// <summary>Número visible: TK-IC-2026-0001.</summary>
    public string Number { get; set; } = string.Empty;
    public int Sequence { get; set; }

    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public TicketStatus Status { get; set; } = TicketStatus.New;
    public TicketPriority Priority { get; set; } = TicketPriority.Medium;
    public TicketSource Source { get; set; } = TicketSource.Manual;

    public Guid? CategoryId { get; set; }
    public TicketCategory? Category { get; set; }

    // Solicitante: empleado registrado o datos sueltos si llegó por email/chat
    public Guid? RequesterEmployeeId { get; set; }
    public Employee? RequesterEmployee { get; set; }
    public string RequesterName { get; set; } = string.Empty;
    public string? RequesterEmail { get; set; }
    public string? RequesterPhone { get; set; }

    public Guid? AssignedToUserId { get; set; }
    public User? AssignedToUser { get; set; }

    /// <summary>Equipo afectado, si aplica.</summary>
    public Guid? AssetId { get; set; }
    public Asset? Asset { get; set; }

    public Guid? SlaPolicyId { get; set; }
    public SlaPolicy? SlaPolicy { get; set; }
    public DateTimeOffset? FirstResponseDueAt { get; set; }
    public DateTimeOffset? ResolutionDueAt { get; set; }
    public DateTimeOffset? FirstRespondedAt { get; set; }
    public bool FirstResponseBreached { get; set; }
    public bool ResolutionBreached { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public string? Resolution { get; set; }

    /// <summary>Identificador del sistema origen (Message-Id del correo, chat id, id externo de la API).</summary>
    public string? ExternalRef { get; set; }
    /// <summary>Hilo del canal externo, para enlazar respuestas posteriores al mismo ticket.</summary>
    public string? ExternalThreadId { get; set; }

    /// <summary>Etiquetas libres separadas por coma.</summary>
    public string? Tags { get; set; }

    public ICollection<TicketComment> Comments { get; set; } = [];
    public ICollection<Attachment> Attachments { get; set; } = [];
    public ICollection<TicketEvent> Events { get; set; } = [];
}

/// <summary>Mensaje del hilo. Los internos no se muestran en el portal ni se envían al solicitante.</summary>
public class TicketComment : BaseEntity
{
    public Guid TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;
    public string Body { get; set; } = string.Empty;
    public bool IsInternal { get; set; }
    public Guid? AuthorUserId { get; set; }
    public User? AuthorUser { get; set; }
    public string AuthorName { get; set; } = string.Empty;
    public string? AuthorEmail { get; set; }
    public TicketSource Source { get; set; } = TicketSource.Manual;
    public string? ExternalRef { get; set; }
    public ICollection<Attachment> Attachments { get; set; } = [];
}

/// <summary>Cambios de estado, reasignaciones y demás historia del ticket.</summary>
public class TicketEvent : BaseEntity
{
    public Guid TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;
    public string Type { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? PerformedBy { get; set; }
}

/// <summary>Archivo almacenado en disco; se cuelga de un ticket, un comentario o un acta.</summary>
public class Attachment : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Guid? TicketId { get; set; }
    public Guid? TicketCommentId { get; set; }
    public Guid? ActaId { get; set; }
    public Guid? AssetId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public string StoragePath { get; set; } = string.Empty;
    public Guid? UploadedByUserId { get; set; }
}
