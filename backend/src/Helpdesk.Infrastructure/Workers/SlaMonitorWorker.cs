using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Infrastructure.Workers;

/// <summary>Marca los incumplimientos de SLA y emite el evento correspondiente una sola vez por ticket.</summary>
public class SlaMonitorWorker(IServiceScopeFactory scopeFactory, ILogger<SlaMonitorWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await CheckAsync(stoppingToken); }
            catch (Exception ex) { logger.LogError(ex, "Error revisando vencimientos de SLA"); }

            try { await Task.Delay(PollInterval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task CheckAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetBypass(true);

        var db = scope.ServiceProvider.GetRequiredService<HelpdeskDbContext>();
        var webhooks = scope.ServiceProvider.GetRequiredService<IWebhookDispatcher>();
        var now = DateTimeOffset.UtcNow;

        var breached = await db.Tickets
            .Where(t => t.Status != TicketStatus.Closed && t.Status != TicketStatus.Cancelled && t.Status != TicketStatus.Resolved)
            .Where(t => (!t.FirstResponseBreached && t.FirstRespondedAt == null && t.FirstResponseDueAt != null && t.FirstResponseDueAt < now)
                     || (!t.ResolutionBreached && t.ResolutionDueAt != null && t.ResolutionDueAt < now))
            .Take(200)
            .ToListAsync(ct);

        foreach (var ticket in breached)
        {
            var kinds = new List<string>();

            if (!ticket.FirstResponseBreached && ticket.FirstRespondedAt is null &&
                ticket.FirstResponseDueAt is { } frDue && frDue < now)
            {
                ticket.FirstResponseBreached = true;
                kinds.Add("first_response");
            }

            if (!ticket.ResolutionBreached && ticket.ResolutionDueAt is { } resDue && resDue < now)
            {
                ticket.ResolutionBreached = true;
                kinds.Add("resolution");
            }

            if (kinds.Count == 0) continue;

            db.TicketEvents.Add(new Domain.Entities.TicketEvent
            {
                TicketId = ticket.Id,
                Type = "sla_breach",
                Description = $"SLA incumplido: {string.Join(", ", kinds)}",
                PerformedBy = "sistema"
            });

            await webhooks.EnqueueAsync(ticket.CompanyId, WebhookEventType.TicketSlaBreached, new
            {
                ticketId = ticket.Id,
                number = ticket.Number,
                subject = ticket.Subject,
                priority = ticket.Priority.ToString(),
                breached = kinds,
                assignedToUserId = ticket.AssignedToUserId
            }, ct);
        }

        if (breached.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            logger.LogWarning("{Count} ticket(s) marcados con incumplimiento de SLA", breached.Count);
        }
    }
}
