using Helpdesk.Domain.Common;

namespace Helpdesk.Domain.Entities;

/// <summary>
/// Empresa del grupo (ICARGY, EFACTURITY, ...). Es la raíz del aislamiento multiempresa:
/// todas las entidades <see cref="ICompanyScoped"/> se filtran por su Id.
/// Guarda además la plantilla textual de las actas, que difiere entre empresas.
/// </summary>
public class Company : BaseEntity
{
    /// <summary>Código corto usado en la numeración: IC, EF. Va dentro de ACT-IC-000-001.</summary>
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? LegalName { get; set; }
    /// <summary>RUC.</summary>
    public string? TaxId { get; set; }
    /// <summary>Ciudad que se imprime en el encabezado del acta.</summary>
    public string City { get; set; } = "Guayaquil";

    /// <summary>
    /// Zona horaria IANA de la empresa. El reloj de los SLA corre en esta hora local,
    /// no en UTC: un horario de 08:30 a 17:30 debe significar eso en la oficina.
    /// </summary>
    public string TimeZoneId { get; set; } = "America/Guayaquil";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? LogoPath { get; set; }
    /// <summary>Color de marca (hex): banda del encabezado, cabecera de la tabla y acentos del panel.</summary>
    public string PrimaryColor { get; set; } = "#1F497D";

    /// <summary>
    /// Color del título del acta. En ICARGY es un azul más claro que la banda; en EFACTURITY
    /// coincide con el color de marca. Se guarda aparte porque no siempre son el mismo.
    /// </summary>
    public string TitleColor { get; set; } = "#0090E8";

    /// <summary>Plantilla del encabezado del PDF.</summary>
    public Enums.ActaHeaderStyle ActaHeaderStyle { get; set; } = Enums.ActaHeaderStyle.Band;

    /// <summary>Nombre del área que entrega/recibe, p. ej. "DEPARTAMENTO IT ICARGY".</summary>
    public string ItDepartmentName { get; set; } = string.Empty;

    /// <summary>Prefijo de numeración de actas de entrega, p. ej. "ACT-IC".</summary>
    public string ActaDeliveryPrefix { get; set; } = "ACT";
    /// <summary>Prefijo de numeración de actas de devolución, p. ej. "DEV-IC".</summary>
    public string ActaReturnPrefix { get; set; } = "DEV";
    /// <summary>Prefijo de numeración de tickets, p. ej. "TK-IC".</summary>
    public string TicketPrefix { get; set; } = "TK";

    /// <summary>Texto del bloque "Declaración" en el acta de entrega.</summary>
    public string DeliveryDeclaration { get; set; } = string.Empty;
    /// <summary>Texto del bloque "Declaración" en el acta de devolución.</summary>
    public string ReturnDeclaration { get; set; } = string.Empty;
    /// <summary>Título del acta de entrega tal como aparece impreso.</summary>
    public string DeliveryTitle { get; set; } = "ACTA DE ENTREGA Y RECEPCIÓN DE EQUIPOS INFORMÁTICOS";
    public string ReturnTitle { get; set; } = "ACTA DE DEVOLUCIÓN Y RECEPCIÓN DE EQUIPOS INFORMÁTICOS";

    public bool IsActive { get; set; } = true;

    public ICollection<UserCompany> Users { get; set; } = [];
    public ICollection<Employee> Employees { get; set; } = [];
    public ICollection<Asset> Assets { get; set; } = [];
}

/// <summary>Persona de la empresa que recibe equipos y/o abre tickets. No necesariamente tiene login.</summary>
public class Employee : BaseEntity, ICompanyScoped, ISoftDeletable
{
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;

    /// <summary>Código interno de nómina, opcional.</summary>
    public string? Code { get; set; }
    public string FullName { get; set; } = string.Empty;
    /// <summary>Cédula / identificación, se imprime en el acta cuando existe.</summary>
    public string? DocumentId { get; set; }
    /// <summary>Cargo: campo CARGO del acta.</summary>
    public string? Position { get; set; }
    public string? Department { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Location { get; set; }
    public Enums.EmployeeStatus Status { get; set; } = Enums.EmployeeStatus.Active;
    public DateOnly? HireDate { get; set; }
    public DateOnly? TerminationDate { get; set; }

    /// <summary>
    /// Identidad de la persona dentro del grupo. Dos fichas de empresas distintas con el mismo
    /// valor son el mismo ser humano.
    ///
    /// Existe porque una persona no se muda de empresa: se liquida en una y entra en otra, con su
    /// propia relación laboral, sus propias actas y su propio inventario. Mover la ficha de empresa
    /// dejaría sin nombre la cadena de custodia de los equipos que tuvo en la primera, así que lo
    /// que se traspasa es la persona, no la fila; esto es lo que deja dicho que son la misma.
    /// </summary>
    public Guid? GroupPersonId { get; set; }

    /// <summary>Usuario del sistema asociado, si el empleado entra al portal.</summary>
    public Guid? UserId { get; set; }
    public User? User { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<AssetAssignment> Assignments { get; set; } = [];
}
