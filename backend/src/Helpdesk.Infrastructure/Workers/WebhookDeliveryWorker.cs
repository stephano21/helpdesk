using System.Net.Http.Headers;
using System.Text;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Infrastructure.Workers;

/// <summary>Entrega los webhooks pendientes con reintentos de espera creciente (1, 2, 4, 8... minutos).</summary>
public class WebhookDeliveryWorker(
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClientFactory,
    ILogger<WebhookDeliveryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ProcessPendingAsync(stoppingToken); }
            catch (Exception ex) { logger.LogError(ex, "Error procesando la cola de webhooks"); }

            try { await Task.Delay(PollInterval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task ProcessPendingAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenant.SetBypass(true);

        var db = scope.ServiceProvider.GetRequiredService<HelpdeskDbContext>();
        var now = DateTimeOffset.UtcNow;

        var pending = await db.WebhookDeliveries
            .Include(d => d.Subscription)
            .Where(d => !d.Succeeded && d.NextAttemptAt != null && d.NextAttemptAt <= now)
            .OrderBy(d => d.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

        if (pending.Count == 0) return;

        var client = httpClientFactory.CreateClient("webhooks");

        foreach (var delivery in pending)
        {
            var subscription = delivery.Subscription;
            if (!subscription.IsActive)
            {
                delivery.NextAttemptAt = null;
                delivery.Error = "Suscripción inactiva";
                continue;
            }

            delivery.Attempts++;

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, subscription.Url)
                {
                    Content = new StringContent(delivery.Payload, Encoding.UTF8, "application/json")
                };
                request.Headers.TryAddWithoutValidation("X-Helpdesk-Event", delivery.EventType.ToString());
                request.Headers.TryAddWithoutValidation("X-Helpdesk-Delivery", delivery.Id.ToString());
                request.Headers.TryAddWithoutValidation("X-Helpdesk-Signature",
                    WebhookDispatcher.Sign(subscription.Secret, delivery.Payload));
                request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Helpdesk-Webhooks", "1.0"));

                using var response = await client.SendAsync(request, ct);
                delivery.StatusCode = (int)response.StatusCode;

                if (response.IsSuccessStatusCode)
                {
                    delivery.Succeeded = true;
                    delivery.DeliveredAt = DateTimeOffset.UtcNow;
                    delivery.NextAttemptAt = null;
                    delivery.Error = null;
                    subscription.LastSuccessAt = delivery.DeliveredAt;
                    subscription.LastError = null;
                }
                else
                {
                    Reschedule(delivery, subscription.MaxAttempts, $"HTTP {(int)response.StatusCode}");
                    subscription.LastError = delivery.Error;
                }
            }
            catch (Exception ex)
            {
                Reschedule(delivery, subscription.MaxAttempts, ex.Message);
                subscription.LastError = delivery.Error;
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private static void Reschedule(Domain.Entities.WebhookDelivery delivery, int maxAttempts, string error)
    {
        delivery.Error = error;
        delivery.NextAttemptAt = delivery.Attempts >= maxAttempts
            ? null
            : DateTimeOffset.UtcNow.AddMinutes(Math.Pow(2, delivery.Attempts));
    }
}
