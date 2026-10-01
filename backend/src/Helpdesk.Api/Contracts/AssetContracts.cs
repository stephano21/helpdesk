using Helpdesk.Domain.Enums;

namespace Helpdesk.Api.Contracts;

public record AssetDto(
    Guid Id, string AssetTag, string Name, Guid CategoryId, string CategoryName,
    string? Brand, string? Model, string? SerialNumber, string? Characteristics, string? Storage,
    AssetCondition Condition, AssetStatus Status, DateOnly? PurchaseDate, decimal? PurchaseCost,
    string Currency, string? SupplierName, string? InvoiceNumber, DateOnly? WarrantyUntil,
    Guid? LocationId, string? LocationName, string? Notes, AssignmentSummary? CurrentAssignment,
    string? MacAddress, string? ImeiOrPhoneNumber);

/// <summary>
/// Tenencia vigente de un equipo. El custodio es una persona o una ubicación —nunca los dos—, así
/// que ambos pares de campos son opcionales y <paramref name="CustodianName"/> trae ya resuelto el
/// nombre que corresponde pintar.
/// </summary>
public record AssignmentSummary(
    Guid AssignmentId, CustodyKind Kind,
    Guid? EmployeeId, string? EmployeeName, string? EmployeePosition,
    Guid? LocationId, string? LocationName,
    string CustodianName,
    DateTimeOffset AssignedAt, DateTimeOffset? ExpectedReturnAt, string? DeliveryActaNumber, Guid? DeliveryActaId);

/// <summary>
/// La etiqueta interna no viaja aquí: la asigna el servidor al crear y luego es inmutable, para
/// que no haya dos equipos con la misma ni saltos por un tecleo.
/// </summary>
public record UpsertAssetRequest(
    string Name, Guid CategoryId, string? Brand, string? Model, string? SerialNumber,
    string? Characteristics, string? Storage, AssetCondition Condition = AssetCondition.Good,
    AssetStatus Status = AssetStatus.Available, DateOnly? PurchaseDate = null, decimal? PurchaseCost = null,
    string Currency = "USD", string? SupplierName = null, string? InvoiceNumber = null,
    DateOnly? WarrantyUntil = null, Guid? LocationId = null, string? Notes = null,
    string? MacAddress = null, string? ImeiOrPhoneNumber = null, string? StatusReason = null);

public record AssetHistoryEntry(
    Guid Id, AssetEventType Type, string Description, DateTimeOffset OccurredAt,
    string? PerformedBy, Guid? ActaId, string? ActaNumber, Guid? TicketId, string? EmployeeName);

public record AssignmentDto(
    Guid Id, Guid AssetId, string AssetTag, string AssetName, string CategoryName,
    CustodyKind Kind,
    Guid? EmployeeId, string? EmployeeName,
    Guid? LocationId, string? LocationName,
    string CustodianName,
    DateTimeOffset AssignedAt, DateTimeOffset? ExpectedReturnAt,
    DateTimeOffset? ReturnedAt, AssignmentStatus Status, AssetCondition ConditionOnDelivery,
    AssetCondition? ConditionOnReturn, string? DeliveryActaNumber, Guid? DeliveryActaId,
    string? ReturnActaNumber, Guid? ReturnActaId, string? Notes);

/// <summary>
/// Cifras del listado de equipos con los filtros puestos. Alimenta la franja que va sobre la
/// tabla; no incluye la página, porque no depende de ella.
/// </summary>
public record AssetListSummary(
    int Total, int Available, int Assigned, int InService, int InRepair, int Retired, decimal TotalValue);

/// <summary>
/// Alta de varios equipos iguales de una misma compra —diez televisores de la misma factura—.
/// Los datos comunes viajan una vez; lo que distingue a cada aparato va en <see cref="Units"/>.
///
/// Si el tipo no exige serie basta con <see cref="Quantity"/>: se crean esas unidades sin más. Si
/// la exige, hay que mandar una entrada por equipo con su serie, porque dos equipos con la misma
/// serie no son dos equipos.
/// </summary>
public record BulkCreateAssetsRequest(
    string Name, Guid CategoryId, string? Brand = null, string? Model = null,
    string? Characteristics = null, string? Storage = null,
    AssetCondition Condition = AssetCondition.Good,
    DateOnly? PurchaseDate = null, decimal? PurchaseCost = null, string Currency = "USD",
    string? SupplierName = null, string? InvoiceNumber = null, DateOnly? WarrantyUntil = null,
    Guid? LocationId = null, string? Notes = null,
    /// <summary>Una entrada por equipo. Manda sobre Quantity cuando viene con contenido.</summary>
    IReadOnlyList<AssetUnitRequest>? Units = null,
    /// <summary>Cuántos crear cuando no hay datos que distingan a cada uno.</summary>
    int Quantity = 1);

/// <summary>Lo único que cambia entre dos equipos idénticos recién comprados.</summary>
public record AssetUnitRequest(
    string? SerialNumber = null, string? MacAddress = null, string? ImeiOrPhoneNumber = null);

public record BulkCreateAssetsResult(int Created, IReadOnlyList<CreatedAssetDto> Assets);

public record CreatedAssetDto(Guid Id, string AssetTag, string? SerialNumber);
