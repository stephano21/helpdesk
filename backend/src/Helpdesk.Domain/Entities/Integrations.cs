using Helpdesk.Domain.Common;
using Helpdesk.Domain.Enums;

namespace Helpdesk.Domain.Entities;

/// <summary>Clave de API por empresa para que sistemas externos creen y consulten tickets.</summary>
public class ApiKey : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    /// <summary>Primeros caracteres visibles de la clave, para identificarla en la UI.</summary>
    public string Prefix { get; set; } = string.Empty;
    /// <summary>Hash de la clave completa; el valor en claro sólo se muestra al crearla.</summary>
    public string KeyHash { get; set; } = string.Empty;
    /// <summary>Permisos separados por coma: tickets:read, tickets:write, assets:read.</summary>
    public string Scopes { get; set; } = "tickets:write";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
}

/// <summary>Suscripción a eventos salientes. Se firma cada envío con HMAC-SHA256 sobre el cuerpo.</summary>
public class WebhookSubscription : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    /// <summary>Secreto para la cabecera X-Helpdesk-Signature.</summary>
    public string Secret { get; set; } = string.Empty;
    /// <summary>Eventos suscritos como CSV de <see cref="WebhookEventType"/>.</summary>
    public string Events { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public int MaxAttempts { get; set; } = 5;
    public DateTimeOffset? LastSuccessAt { get; set; }
    public string? LastError { get; set; }
}

/// <summary>Intento de entrega de un webhook, con reintentos exponenciales.</summary>
public class WebhookDelivery : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Guid SubscriptionId { get; set; }
    public WebhookSubscription Subscription { get; set; } = null!;
    public WebhookEventType EventType { get; set; }
    public string Payload { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public bool Succeeded { get; set; }
    public int? StatusCode { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
}

/// <summary>Buzón IMAP vigilado: cada correo nuevo se convierte en ticket o en respuesta a uno existente.</summary>
public class InboundEmailAccount : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public string EmailAddress { get; set; } = string.Empty;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 993;
    public bool UseSsl { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    /// <summary>Contraseña cifrada con la clave de la aplicación.</summary>
    public string PasswordEncrypted { get; set; } = string.Empty;
    public string Folder { get; set; } = "INBOX";
    /// <summary>Cada cuánto se revisa el buzón.</summary>
    public int PollIntervalSeconds { get; set; } = 120;
    public Guid? DefaultCategoryId { get; set; }
    public TicketPriority DefaultPriority { get; set; } = TicketPriority.Medium;
    /// <summary>Marca los correos como leídos tras procesarlos.</summary>
    public bool MarkAsRead { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastSyncAt { get; set; }
    public string? LastError { get; set; }
}

/// <summary>Configuración SMTP saliente por empresa (respuestas y notificaciones de tickets).</summary>
public class OutboundEmailSettings : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool UseStartTls { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string PasswordEncrypted { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

/// <summary>Bot de Telegram o número de WhatsApp Cloud API que abre tickets desde el chat.</summary>
public class ChatIntegration : BaseEntity, ICompanyScoped
{
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;
    public ChatProvider Provider { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Telegram: bot token. WhatsApp: access token permanente de la app de Meta.</summary>
    public string AccessTokenEncrypted { get; set; } = string.Empty;
    /// <summary>WhatsApp: phone_number_id. Telegram: no se usa.</summary>
    public string? PhoneNumberId { get; set; }
    /// <summary>Token que valida el webhook entrante (verify token de Meta / secret de Telegram).</summary>
    public string VerifyToken { get; set; } = string.Empty;
    /// <summary>Ruta pública única del webhook de esta integración.</summary>
    public string WebhookSlug { get; set; } = string.Empty;
    public Guid? DefaultCategoryId { get; set; }
    public TicketPriority DefaultPriority { get; set; } = TicketPriority.Medium;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastMessageAt { get; set; }
    public string? LastError { get; set; }
}
