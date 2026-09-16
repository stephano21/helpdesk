using Helpdesk.Domain.Common;
using Helpdesk.Domain.Enums;

namespace Helpdesk.Domain.Entities;

/// <summary>
/// Sitio de la empresa donde un equipo puede quedar en servicio: la sala de reuniones, la
/// recepción, una bodega. Es la otra clase de custodio que reconoce el sistema, junto a
/// <see cref="Employee"/>: el televisor de la sala no lo recibe nadie a título personal —nadie se
/// lo lleva a casa ni firma por él cada vez que cambia de usuario—, responde por él el área.
///
/// Sustituye al texto libre que antes guardaba el equipo en su ficha: «Sala de reuniones»,
/// «sala reuniones» y «Sala Reunion 3er piso» eran tres sitios distintos para el sistema.
/// </summary>
public class Location : BaseEntity, ICompanyScoped, ISoftDeletable
{
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;

    /// <summary>Nombre con que se la conoce en la oficina. Único dentro de la empresa.</summary>
    public string Name { get; set; } = string.Empty;

    public LocationKind Kind { get; set; } = LocationKind.Office;

    /// <summary>Referencia para encontrarla: «Piso 3, ala norte».</summary>
    public string? Description { get; set; }

    /// <summary>
    /// Jefe de área o encargado de oficina que responde por los equipos en servicio aquí. Es
    /// quien firma el acta cuando se emite: sin responsable no hay a quién pedirle la firma, así
    /// que la puesta en servicio con acta lo exige.
    /// </summary>
    public Guid? ResponsibleEmployeeId { get; set; }
    public Employee? ResponsibleEmployee { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>Tenencias de área abiertas y cerradas en este sitio.</summary>
    public ICollection<AssetAssignment> Assignments { get; set; } = [];
}
