using Helpdesk.Domain.Enums;

namespace Helpdesk.Api.Contracts;

public record DigitalAssetTypeDto(
    Guid Id, string Code, string Name, string? Icon, bool IsContainer,
    string? IdentifierLabel, int SortOrder, bool IsActive, int NodeCount);

/// <summary>Fila del árbol. Trae lo justo para pintar el nodo y su rama.</summary>
public record DigitalAssetNode(
    Guid Id, Guid? ParentId, Guid TypeId, string TypeCode, string TypeName, string? Icon,
    string Name, string? Identifier, string? Url, string? Provider, string? Region,
    DigitalEnvironment Environment, bool IsPaid, decimal? Cost, string Currency,
    BillingCycle BillingCycle, DateOnly? RenewsAt, string Path, int Depth,
    bool IsActive, int CredentialCount, int ChildCount);

public record DigitalAssetDetail(
    Guid Id, Guid? ParentId, Guid TypeId, string TypeName, string? IdentifierLabel,
    string Name, string? Identifier, string? Url, string? Provider, string? Region,
    DigitalEnvironment Environment, bool IsPaid, decimal? Cost, string Currency,
    BillingCycle BillingCycle, DateOnly? RenewsAt, string? PaymentMethod,
    Guid? OwnerEmployeeId, string? OwnerName, string? Notes, string? Attributes,
    string Path, int Depth, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt,
    IReadOnlyList<BreadcrumbItem> Breadcrumb,
    IReadOnlyList<DigitalAssetNode> Children,
    IReadOnlyList<CredentialSummary> Credentials);

public record BreadcrumbItem(Guid Id, string Name, string TypeName);

public record UpsertDigitalAssetRequest(
    string Name,
    Guid TypeId,
    Guid? ParentId = null,
    string? Identifier = null,
    string? Url = null,
    string? Provider = null,
    string? Region = null,
    DigitalEnvironment Environment = DigitalEnvironment.NotApplicable,
    bool IsPaid = false,
    decimal? Cost = null,
    string Currency = "USD",
    BillingCycle BillingCycle = BillingCycle.None,
    DateOnly? RenewsAt = null,
    string? PaymentMethod = null,
    Guid? OwnerEmployeeId = null,
    string? Notes = null,
    string? Attributes = null,
    bool IsActive = true);

public record MoveDigitalAssetRequest(Guid? ParentId);

/// <summary>Resultado de búsqueda: lo importante es la ruta, que responde «¿dónde está esto?».</summary>
public record DigitalAssetSearchResult(
    Guid Id, string Name, string TypeName, string? Icon, string Path,
    string? Identifier, string? Url, string? Provider, string? Region,
    DigitalEnvironment Environment, int CredentialCount);

/// <summary>Metadatos de una credencial. El secreto nunca viaja aquí.</summary>
public record CredentialSummary(
    Guid Id, string Label, CredentialKind Kind, string? Username, string? Url, string? Notes,
    bool HasTwoFactor, string? TwoFactorNotes, DateOnly? RotatedAt, DateOnly? ExpiresAt,
    int RevealCount, DateTimeOffset? LastRevealedAt, string? LastRevealedBy);

public record UpsertCredentialRequest(
    string Label,
    CredentialKind Kind = CredentialKind.UserPassword,
    string? Username = null,
    /// <summary>Vacío al editar significa «conservar el secreto actual».</summary>
    string? Secret = null,
    string? Url = null,
    string? Notes = null,
    bool HasTwoFactor = false,
    string? TwoFactorNotes = null,
    DateOnly? RotatedAt = null,
    DateOnly? ExpiresAt = null);

public record RevealedCredential(Guid Id, string Label, string? Username, string Secret);

/// <summary>Renovaciones de servicios y vencimientos de credenciales que se acercan.</summary>
public record UpcomingExpiry(
    Guid AssetId, string AssetName, string Path, string Kind, string Detail,
    DateOnly Date, int DaysLeft, decimal? Cost, string? Currency);

/// <summary>Nodo inactivado, para la papelera del inventario digital.</summary>
public record DeletedDigitalAssetDto(
    Guid Id, string Name, string Path, string TypeName, int Depth, DateTimeOffset DeletedAt,
    bool ParentAlsoDeleted, int Credentials);

/// <summary>Credencial inactivada cuyo nodo sigue activo.</summary>
public record DeletedCredentialDto(
    Guid Id, string Label, string Kind, string AssetName, string AssetPath, DateTimeOffset DeletedAt);
