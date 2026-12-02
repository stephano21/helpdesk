namespace Helpdesk.Domain.Enums;

/// <summary>Rol del usuario dentro de una empresa concreta.</summary>
public enum CompanyRole
{
    /// <summary>Empleado: sólo portal de autoservicio (sus tickets y sus equipos).</summary>
    Employee = 0,
    /// <summary>Técnico de soporte: gestiona tickets, equipos y actas.</summary>
    Technician = 10,
    /// <summary>Administrador de la empresa: además configura catálogos, SLA e integraciones.</summary>
    CompanyAdmin = 20
}

public enum EmployeeStatus { Active = 0, OnLeave = 1, Inactive = 2 }

/// <summary>Situación operativa del equipo.</summary>
public enum AssetStatus
{
    Available = 0,
    /// <summary>En poder de una persona, que firmó por él.</summary>
    Assigned = 1,
    InRepair = 2,
    Reserved = 3,
    Retired = 4,
    Lost = 5,
    Stolen = 6,
    /// <summary>
    /// En uso en una ubicación de la oficina —el televisor de la sala, la impresora del piso—.
    /// No está disponible para entregar, pero tampoco lo tiene nadie a título personal.
    /// </summary>
    InService = 7
}

/// <summary>Clase de sitio, para agrupar y para saber qué se espera de él.</summary>
public enum LocationKind
{
    Office = 0,
    MeetingRoom = 1,
    Reception = 2,
    Warehouse = 3,
    ServerRoom = 4,
    CommonArea = 5,
    Other = 6
}

/// <summary>Quién custodia el equipo en una tenencia: una persona o una ubicación.</summary>
public enum CustodyKind { Employee = 0, Location = 1 }

/// <summary>Estado físico, se imprime en la columna ESTADO del acta.</summary>
public enum AssetCondition { New = 0, Good = 1, Fair = 2, Poor = 3, Damaged = 4 }

public enum AssignmentStatus { Active = 0, Returned = 1, Cancelled = 2 }

public enum AssetEventType
{
    Created = 0,
    Updated = 1,
    Assigned = 2,
    Returned = 3,
    StatusChanged = 4,
    Maintenance = 5,
    ActaIssued = 6,
    TicketLinked = 7,
    Retired = 8,
    /// <summary>Quedó en uso en una ubicación, bajo la responsabilidad del área.</summary>
    PlacedInService = 9,
    /// <summary>Salió de servicio en esa ubicación y volvió al inventario.</summary>
    RemovedFromService = 10
}

/// <summary>Cómo se imprime el encabezado del acta, según la plantilla de cada empresa.</summary>
public enum ActaHeaderStyle
{
    /// <summary>Banda de color a sangre completa con el logo en blanco encima (plantilla de ICARGY).</summary>
    Band = 0,
    /// <summary>Sin banda: sólo el logo arriba a la izquierda y el número a la derecha (plantilla de EFACTURITY).</summary>
    Plain = 1
}

/// <summary>ACT-xx = entrega, DEV-xx = devolución.</summary>
public enum ActaType { Delivery = 0, Return = 1 }

public enum ActaStatus { Draft = 0, Issued = 1, Signed = 2, Voided = 3 }

public enum TicketStatus
{
    New = 0,
    Open = 1,
    Pending = 2,
    OnHold = 3,
    Resolved = 4,
    Closed = 5,
    Cancelled = 6
}

public enum TicketPriority { Low = 0, Medium = 1, High = 2, Critical = 3 }

/// <summary>Canal por el que entró el ticket.</summary>
public enum TicketSource
{
    Manual = 0,
    Portal = 1,
    Email = 2,
    Api = 3,
    Telegram = 4,
    WhatsApp = 5,
    Phone = 6,
    Monitoring = 7
}

public enum ChatProvider { Telegram = 0, WhatsApp = 1 }

/// <summary>Entorno al que pertenece un activo digital.</summary>
public enum DigitalEnvironment
{
    /// <summary>No aplica: cuentas, suscripciones, regiones.</summary>
    NotApplicable = 0,
    Production = 1,
    Staging = 2,
    Development = 3
}

/// <summary>Periodicidad del cobro de un servicio de pago.</summary>
public enum BillingCycle
{
    None = 0,
    Monthly = 1,
    Annual = 2,
    /// <summary>Se paga por consumo; el monto mensual es una estimación.</summary>
    Metered = 3,
    OneTime = 4
}

/// <summary>Qué clase de secreto guarda una credencial.</summary>
public enum CredentialKind
{
    UserPassword = 0,
    ApiKey = 1,
    Token = 2,
    SshKey = 3,
    Certificate = 4,
    ConnectionString = 5,
    RecoveryCodes = 6,
    Other = 7
}

public enum WebhookEventType
{
    TicketCreated = 0,
    TicketUpdated = 1,
    TicketStatusChanged = 2,
    TicketCommented = 3,
    TicketResolved = 4,
    TicketClosed = 5,
    TicketSlaBreached = 6,
    AssetAssigned = 7,
    AssetReturned = 8,
    ActaIssued = 9,
    ActaSigned = 10
}

/// <summary>Estado de un respaldo de la base.</summary>
public enum BackupStatus
{
    /// <summary>Se está generando; el archivo todavía no existe.</summary>
    Running = 0,
    Completed = 1,
    Failed = 2
}

