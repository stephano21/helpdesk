using Helpdesk.Domain.Common;
using Helpdesk.Domain.Enums;

namespace Helpdesk.Domain.Entities;

/// <summary>
/// Tipo de nodo del inventario digital: cuenta de proveedor, región, instancia, sitio web,
/// app móvil… Es un catálogo compartido por todo el grupo, igual que los tipos de equipo.
/// </summary>
public class DigitalAssetType : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>Nombre del icono en el panel.</summary>
    public string? Icon { get; set; }
    /// <summary>Si suele contener otros nodos (una cuenta, una región) o si es una hoja (un sitio).</summary>
    public bool IsContainer { get; set; }
    /// <summary>Etiqueta con que se pide el identificador propio del proveedor: "ID de instancia", "Package name".</summary>
    public string? IdentifierLabel { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Un nodo del inventario digital. La jerarquía es libre y de profundidad ilimitada, para poder
/// modelar «Cuenta AWS Producción → us-east-1 → instancia i-0abc → tienda.icargy.com» y responder
/// también al revés: dado un sitio, en qué cuenta y región vive.
/// </summary>
public class DigitalAsset : BaseEntity, ICompanyScoped, ISoftDeletable
{
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;

    public Guid? ParentId { get; set; }
    public DigitalAsset? Parent { get; set; }
    public ICollection<DigitalAsset> Children { get; set; } = [];

    public Guid TypeId { get; set; }
    public DigitalAssetType Type { get; set; } = null!;

    public string Name { get; set; } = string.Empty;

    /// <summary>Identificador en el proveedor: i-0abc123, un ARN, el package name de la app, el dominio.</summary>
    public string? Identifier { get; set; }
    public string? Url { get; set; }

    /// <summary>Proveedor o plataforma: AWS, Google Cloud, Cloudflare, Play Console…</summary>
    public string? Provider { get; set; }
    /// <summary>Región o zona del proveedor: us-east-1, southamerica-east1.</summary>
    public string? Region { get; set; }

    public DigitalEnvironment Environment { get; set; } = DigitalEnvironment.NotApplicable;

    // --- Servicios de pago externos ---
    public bool IsPaid { get; set; }
    /// <summary>Costo del ciclo indicado en <see cref="BillingCycle"/>.</summary>
    public decimal? Cost { get; set; }
    public string Currency { get; set; } = "USD";
    public BillingCycle BillingCycle { get; set; } = BillingCycle.None;
    /// <summary>Próxima renovación o vencimiento; alimenta el aviso de «vence pronto».</summary>
    public DateOnly? RenewsAt { get; set; }
    /// <summary>Cómo se paga: tarjeta corporativa, débito, transferencia.</summary>
    public string? PaymentMethod { get; set; }

    /// <summary>Persona responsable del activo dentro de la empresa.</summary>
    public Guid? OwnerEmployeeId { get; set; }
    public Employee? OwnerEmployee { get; set; }

    public string? Notes { get; set; }

    /// <summary>Campos libres específicos del tipo, en JSON. Permite anotar lo que no cabe en las columnas.</summary>
    public string? Attributes { get; set; }

    /// <summary>
    /// Ruta completa desde la raíz, separada por « / ». Se recalcula al mover o renombrar un nodo
    /// y evita recorrer la jerarquía hacia arriba para mostrar migas de pan o resultados de búsqueda.
    /// </summary>
    public string Path { get; set; } = string.Empty;
    public int Depth { get; set; }

    /// <summary>
    /// Todo lo buscable del nodo, en minúsculas y sin tildes. Se mantiene al guardar para que la
    /// búsqueda no dependa de extensiones de Postgres ni de cómo teclee la gente.
    /// </summary>
    public string SearchText { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<DigitalAssetCredential> Credentials { get; set; } = [];
}

/// <summary>
/// Credencial asociada a un nodo. El secreto se guarda cifrado y cada vez que alguien lo revela
/// queda registrado en la bitácora de auditoría.
/// </summary>
public class DigitalAssetCredential : BaseEntity, ICompanyScoped, ISoftDeletable
{
    public Guid CompanyId { get; set; }
    public Guid AssetId { get; set; }
    public DigitalAsset Asset { get; set; } = null!;

    /// <summary>Para qué es: «Consola AWS root», «Llave de despliegue», «Play Console».</summary>
    public string Label { get; set; } = string.Empty;
    public CredentialKind Kind { get; set; } = CredentialKind.UserPassword;

    public string? Username { get; set; }
    /// <summary>Secreto cifrado con AES-GCM; nunca sale en los listados.</summary>
    public string SecretEncrypted { get; set; } = string.Empty;
    /// <summary>Dónde se usa esta credencial.</summary>
    public string? Url { get; set; }
    public string? Notes { get; set; }

    /// <summary>Si el acceso tiene segundo factor y dónde está configurado.</summary>
    public bool HasTwoFactor { get; set; }
    public string? TwoFactorNotes { get; set; }

    public DateOnly? RotatedAt { get; set; }
    public DateOnly? ExpiresAt { get; set; }

    public int RevealCount { get; set; }
    public DateTimeOffset? LastRevealedAt { get; set; }
    public string? LastRevealedBy { get; set; }

    /// <summary>
    /// Se inactiva en vez de borrarse: una contraseña retirada sigue siendo la que estuvo en uso
    /// y hace falta para entender la bitácora de quién la reveló y cuándo.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; set; }
}
