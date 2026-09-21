using Helpdesk.Domain.Enums;

namespace Helpdesk.Api.Contracts;

public record CompanyDto(
    Guid Id, string Code, string Name, string? LegalName, string? TaxId, string City,
    string? Address, string? Phone, string? Email, string PrimaryColor, string TitleColor,
    ActaHeaderStyle ActaHeaderStyle, string? LogoPath,
    string ItDepartmentName, string? ActaDeliveryPrefix, string? ActaReturnPrefix, string? TicketPrefix,
    string DeliveryTitle, string ReturnTitle, string DeliveryDeclaration, string ReturnDeclaration, bool IsActive);

public record UpsertCompanyRequest(
    /// <summary>Opcional al crear: si viene vacío se deriva del nombre. No cambia después.</summary>
    string? Code, string Name, string? LegalName, string? TaxId, string City,
    string? Address, string? Phone, string? Email, string PrimaryColor, string TitleColor,
    ActaHeaderStyle ActaHeaderStyle,
    string ItDepartmentName, string? ActaDeliveryPrefix, string? ActaReturnPrefix, string? TicketPrefix,
    string DeliveryTitle, string ReturnTitle, string DeliveryDeclaration, string ReturnDeclaration, bool IsActive = true);

public record AssetCategoryDto(
    Guid Id, string Code, string Name, string? Icon, bool RequiresSerial, bool TracksSpecs,
    int SortOrder, bool IsActive,
    /// <summary>Equipos registrados con este tipo en todo el grupo; sirve para saber si está en uso.</summary>
    int AssetCount);

/// <summary>
/// Alta o edición de un tipo de equipo. El catálogo es compartido por todas las empresas del grupo:
/// un tipo nuevo queda disponible en todas. El código corto lo deriva el servidor del nombre y no
/// cambia después: va impreso en la etiqueta de cada equipo del tipo.
/// </summary>
public record UpsertAssetCategoryRequest(
    string Name,
    string? Icon = null,
    bool RequiresSerial = true,
    bool TracksSpecs = false,
    int SortOrder = 0,
    bool IsActive = true);

public record EmployeeDto(
    Guid Id, string FullName, string? Code, string? DocumentId, string? Position, string? Department,
    string? Email, string? Phone, string? Location, EmployeeStatus Status,
    DateOnly? HireDate, DateOnly? TerminationDate,
    /// <summary>Cuenta del portal vinculada, si la persona entra al sistema.</summary>
    Guid? UserId, string? UserEmail,
    int AssignedAssetsCount, int OpenTicketsCount);

public record UpsertEmployeeRequest(
    string FullName, string? Code, string? DocumentId, string? Position, string? Department,
    string? Email, string? Phone, string? Location, EmployeeStatus Status = EmployeeStatus.Active,
    DateOnly? HireDate = null, DateOnly? TerminationDate = null);

public record UserDto(
    Guid Id, string Email, string FullName, string? Phone, bool IsActive, bool IsSuperAdmin,
    DateTimeOffset? LastLoginAt, IReadOnlyList<UserCompanyDto> Companies);

public record UserCompanyDto(Guid CompanyId, string CompanyName, CompanyRole Role, bool IsDefault);

public record CreateUserRequest(
    string Email, string FullName, string Password, string? Phone,
    CompanyRole Role = CompanyRole.Technician, bool IsSuperAdmin = false, Guid? EmployeeId = null);

public record UpdateUserRequest(string FullName, string? Phone, bool IsActive, CompanyRole? Role);

/// <summary>Cifras del listado de personas con los filtros puestos.</summary>
public record EmployeeListSummary(
    int Total, int Active, int OnLeave, int Inactive, int WithAssets, int WithPortalAccess);

/// <summary>
/// Traspaso de una persona a otra empresa del grupo. No mueve la ficha: crea una nueva en la
/// empresa destino y, si la persona se va, cierra la de origen. Las dos quedan enlazadas como la
/// misma persona.
/// </summary>
public record TransferEmployeeRequest(
    Guid TargetCompanyId,
    /// <summary>true cuando sigue trabajando también aquí; false cuando se va a la otra empresa.</summary>
    bool KeepInCurrentCompany = false,
    /// <summary>Fecha de ingreso en la empresa destino. Por omisión, hoy.</summary>
    DateOnly? HireDate = null,
    /// <summary>Fecha de salida de la empresa actual. Sólo se usa cuando la persona se va.</summary>
    DateOnly? TerminationDate = null);

public record TransferEmployeeResult(
    Guid EmployeeId, string CompanyName, bool ClosedInOrigin);

/// <summary>Ficha de la misma persona en otra empresa del grupo.</summary>
public record EmployeeElsewhere(
    Guid EmployeeId, Guid CompanyId, string CompanyCode, string CompanyName,
    string FullName, string? Position, EmployeeStatus Status, int ActiveAssets);
