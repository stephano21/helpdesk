using Helpdesk.Domain.Enums;

namespace Helpdesk.Api.Contracts;

public record AssetDto(
    Guid Id, string AssetTag, string Name, Guid CategoryId, string CategoryName,
    string? Brand, string? Model, string? SerialNumber, string? Characteristics, string? Storage,
    AssetCondition Condition, AssetStatus Status, DateOnly? PurchaseDate, decimal? PurchaseCost,
    string Currency, string? SupplierName, string? InvoiceNumber, DateOnly? WarrantyUntil,
    string? Location, string? Notes, AssignmentSummary? CurrentAssignment);

public record AssignmentSummary(
    Guid AssignmentId, Guid EmployeeId, string EmployeeName, string? EmployeePosition,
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
    DateOnly? WarrantyUntil = null, string? Location = null, string? Notes = null,
    string? MacAddress = null, string? ImeiOrPhoneNumber = null);

public record AssetHistoryEntry(
    Guid Id, AssetEventType Type, string Description, DateTimeOffset OccurredAt,
    string? PerformedBy, Guid? ActaId, string? ActaNumber, Guid? TicketId, string? EmployeeName);

public record AssignmentDto(
    Guid Id, Guid AssetId, string AssetTag, string AssetName, string CategoryName,
    Guid EmployeeId, string EmployeeName, DateTimeOffset AssignedAt, DateTimeOffset? ExpectedReturnAt,
    DateTimeOffset? ReturnedAt, AssignmentStatus Status, AssetCondition ConditionOnDelivery,
    AssetCondition? ConditionOnReturn, string? DeliveryActaNumber, Guid? DeliveryActaId,
    string? ReturnActaNumber, Guid? ReturnActaId, string? Notes);
