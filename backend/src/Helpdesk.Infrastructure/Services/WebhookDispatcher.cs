using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Infrastructure.Services;

/// <summary>
/// Encola eventos salientes para las suscripciones activas de la empresa.
/// La entrega real corre en segundo plano (<c>WebhookDeliveryWorker</c>) con reintentos exponenciales.
/// </summary>
public interface IWebhookDispatcher
{
    Task EnqueueAsync(Guid companyId, WebhookEventType eventType, object payload, CancellationToken ct = default);
}

public class WebhookDispatcher(HelpdeskDbContext db, ILogger<WebhookDispatcher> logger) : IWebhookDispatcher
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task EnqueueAsync(Guid companyId, WebhookEventType eventType, object payload, CancellationToken ct = default)
    {
        var name = eventType.ToString();

        var subscriptions = await db.WebhookSubscriptions
            .IgnoreQueryFilters()
            .Where(s => s.CompanyId == companyId && s.IsActive && s.Events.Contains(name))
            .ToListAsync(ct);

        if (subscriptions.Count == 0) return;

        var body = JsonSerializer.Serialize(new
        {
            id = Guid.CreateVersion7(),
            @event = name,
            companyId,
            occurredAt = DateTimeOffset.UtcNow,
            data = payload
        }, Json);

        foreach (var subscription in subscriptions)
        {
            db.WebhookDeliveries.Add(new WebhookDelivery
            {
                CompanyId = companyId,
                SubscriptionId = subscription.Id,
                EventType = eventType,
                Payload = body,
                NextAttemptAt = DateTimeOffset.UtcNow
            });
        }

        logger.LogInformation("Webhook {Event} encolado para {Count} suscripción(es)", name, subscriptions.Count);
    }

    /// <summary>Firma que se envía en X-Helpdesk-Signature para que el receptor valide el origen.</summary>
    public static string Sign(string secret, string payload)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return "sha256=" + Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
    }
}
