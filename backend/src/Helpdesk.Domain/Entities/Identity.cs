using Helpdesk.Domain.Common;
using Helpdesk.Domain.Enums;

namespace Helpdesk.Domain.Entities;

/// <summary>Cuenta de acceso. Un usuario puede pertenecer a varias empresas con un rol distinto en cada una.</summary>
public class User : BaseEntity, ISoftDeletable
{
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? AvatarPath { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Acceso transversal a todas las empresas y a la configuración global.</summary>
    public bool IsSuperAdmin { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public bool MustChangePassword { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<UserCompany> Companies { get; set; } = [];
    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
}

/// <summary>Membresía usuario ↔ empresa con su rol.</summary>
public class UserCompany : BaseEntity, ICompanyScoped
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;
    public CompanyRole Role { get; set; } = CompanyRole.Employee;
    /// <summary>Empresa que se abre por defecto al iniciar sesión.</summary>
    public bool IsDefault { get; set; }
}

public class RefreshToken : BaseEntity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? CreatedByIp { get; set; }
    public bool IsActive => RevokedAt is null && DateTimeOffset.UtcNow < ExpiresAt;
}

/// <summary>Rastro de acciones sensibles (altas, asignaciones, emisión y anulación de actas).</summary>
public class AuditLog : BaseEntity
{
    public Guid? CompanyId { get; set; }
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public Guid? EntityId { get; set; }
    /// <summary>JSON con el detalle del cambio.</summary>
    public string? Data { get; set; }
    public string? IpAddress { get; set; }
}
