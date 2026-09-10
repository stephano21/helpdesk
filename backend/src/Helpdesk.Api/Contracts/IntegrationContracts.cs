using Helpdesk.Domain.Enums;

namespace Helpdesk.Api.Contracts;

public record ApiKeyDto(
    Guid Id, string Name, string Prefix, string Scopes, bool IsActive,
    DateTimeOffset? ExpiresAt, DateTimeOffset? LastUsedAt, DateTimeOffset CreatedAt);

/// <summary>La clave en claro se devuelve una única vez, al crearla.</summary>
public record CreateApiKeyResponse(ApiKeyDto Key, string PlainTextKey);

public record CreateApiKeyRequest(string Name, string Scopes = "tickets:write,tickets:read", DateTimeOffset? ExpiresAt = null);

public record WebhookDto(
    Guid Id, string Name, string Url, string Events, bool IsActive, int MaxAttempts,
    DateTimeOffset? LastSuccessAt, string? LastError);

public record CreateWebhookResponse(WebhookDto Webhook, string Secret);

public record UpsertWebhookRequest(string Name, string Url, IReadOnlyList<WebhookEventType> Events, bool IsActive = true, int MaxAttempts = 5);

public record WebhookDeliveryDto(
    Guid Id, WebhookEventType EventType, int Attempts, bool Succeeded, int? StatusCode,
    string? Error, DateTimeOffset CreatedAt, DateTimeOffset? DeliveredAt);

public record InboundEmailDto(
    Guid Id, string Name, string EmailAddress, string Host, int Port, bool UseSsl, string Username,
    string Folder, int PollIntervalSeconds, Guid? DefaultCategoryId, TicketPriority DefaultPriority,
    bool MarkAsRead, bool IsActive, DateTimeOffset? LastSyncAt, string? LastError);

public record UpsertInboundEmailRequest(
    string Name, string EmailAddress, string Host, int Port, bool UseSsl, string Username,
    string? Password, string Folder = "INBOX", int PollIntervalSeconds = 120,
    Guid? DefaultCategoryId = null, TicketPriority DefaultPriority = TicketPriority.Medium,
    bool MarkAsRead = true, bool IsActive = true);

public record OutboundEmailDto(
    Guid Id, string Host, int Port, bool UseStartTls, string Username, string FromAddress, string FromName, bool IsActive);

public record UpsertOutboundEmailRequest(
    string Host, int Port, bool UseStartTls, string Username, string? Password,
    string FromAddress, string FromName, bool IsActive = true);

public record ChatIntegrationDto(
    Guid Id, ChatProvider Provider, string Name, string? PhoneNumberId, string WebhookSlug,
    string WebhookUrl, Guid? DefaultCategoryId, TicketPriority DefaultPriority,
    bool IsActive, DateTimeOffset? LastMessageAt, string? LastError);

public record UpsertChatIntegrationRequest(
    ChatProvider Provider, string Name, string? AccessToken, string? PhoneNumberId,
    string? VerifyToken, Guid? DefaultCategoryId = null,
    TicketPriority DefaultPriority = TicketPriority.Medium, bool IsActive = true);
