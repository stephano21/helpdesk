using Helpdesk.Domain.Enums;

namespace Helpdesk.Api.Contracts;

public record TicketListItem(
    Guid Id, string Number, string Subject, TicketStatus Status, TicketPriority Priority, TicketSource Source,
    string? CategoryName, string? CategoryColor, string RequesterName, string? AssignedToName,
    string? AssetTag, DateTimeOffset CreatedAt, DateTimeOffset? ResolutionDueAt,
    bool FirstResponseBreached, bool ResolutionBreached);

public record TicketDto(
    Guid Id, string Number, string Subject, string Description, TicketStatus Status, TicketPriority Priority,
    TicketSource Source, Guid? CategoryId, string? CategoryName, Guid? RequesterEmployeeId, string RequesterName,
    string? RequesterEmail, string? RequesterPhone, Guid? AssignedToUserId, string? AssignedToName,
    Guid? AssetId, string? AssetTag, string? AssetName, DateTimeOffset CreatedAt,
    DateTimeOffset? FirstResponseDueAt, DateTimeOffset? ResolutionDueAt, DateTimeOffset? FirstRespondedAt,
    DateTimeOffset? ResolvedAt, DateTimeOffset? ClosedAt, bool FirstResponseBreached, bool ResolutionBreached,
    string? Resolution, string? Tags,
    IReadOnlyList<TicketCommentDto> Comments, IReadOnlyList<TicketEventDto> Events, IReadOnlyList<AttachmentDto> Attachments);

public record TicketCommentDto(
    Guid Id, string Body, bool IsInternal, string AuthorName, TicketSource Source,
    DateTimeOffset CreatedAt, IReadOnlyList<AttachmentDto> Attachments);

public record TicketEventDto(Guid Id, string Type, string Description, string? PerformedBy, DateTimeOffset CreatedAt);

public record AttachmentDto(Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset CreatedAt);

public record CreateTicketDto(
    string Subject,
    string Description,
    TicketPriority? Priority = null,
    Guid? CategoryId = null,
    Guid? RequesterEmployeeId = null,
    string? RequesterName = null,
    string? RequesterEmail = null,
    string? RequesterPhone = null,
    Guid? AssignedToUserId = null,
    Guid? AssetId = null,
    string? Tags = null,
    TicketSource Source = TicketSource.Manual);

public record UpdateTicketDto(
    string? Subject, TicketPriority? Priority, Guid? CategoryId, Guid? AssetId, string? Tags);

public record AddCommentDto(string Body, bool IsInternal = false);

public record ChangeStatusDto(TicketStatus Status, string? Resolution = null);

public record AssignTicketDto(Guid? UserId);

public record TicketCategoryDto(
    Guid Id, string Name, string? Description, string? Color, TicketPriority DefaultPriority,
    Guid? DefaultAssigneeUserId, Guid? SlaPolicyId, int SortOrder, bool IsActive);

public record UpsertTicketCategoryRequest(
    string Name, string? Description, string? Color, TicketPriority DefaultPriority = TicketPriority.Medium,
    Guid? DefaultAssigneeUserId = null, Guid? SlaPolicyId = null, int SortOrder = 0, bool IsActive = true);

public record SlaPolicyDto(
    Guid Id, string Name, TicketPriority Priority, int FirstResponseMinutes, int ResolutionMinutes,
    bool BusinessHoursOnly, TimeOnly BusinessStart, TimeOnly BusinessEnd, string BusinessDays, bool IsActive, bool IsDefault);

public record UpsertSlaPolicyRequest(
    string Name, TicketPriority Priority, int FirstResponseMinutes, int ResolutionMinutes,
    bool BusinessHoursOnly = true, TimeOnly? BusinessStart = null, TimeOnly? BusinessEnd = null,
    string BusinessDays = "1,2,3,4,5", bool IsActive = true, bool IsDefault = false);

/// <summary>Cifras del listado de tickets con los filtros puestos.</summary>
public record TicketListSummary(
    int Total, int New, int Open, int Pending, int Resolved, int Closed, int Breached);
