namespace Helpdesk.Domain.Common;

/// <summary>Base para todas las entidades persistidas: identidad y auditoría mínima.</summary>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

/// <summary>Marca una entidad como perteneciente a una empresa. El DbContext aplica un filtro global sobre CompanyId.</summary>
public interface ICompanyScoped
{
    Guid CompanyId { get; set; }
}

/// <summary>Entidades que se ocultan en vez de borrarse.</summary>
public interface ISoftDeletable
{
    DateTimeOffset? DeletedAt { get; set; }
}
