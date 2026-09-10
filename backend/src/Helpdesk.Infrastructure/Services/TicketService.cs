using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Infrastructure.Services;

/// <summary>
/// Alta de ticket. Sirve igual al alta manual, al portal, a la API pública
/// y a los canales automáticos (correo, Telegram, WhatsApp).
/// </summary>
public record CreateTicketRequest(
    string Subject,
    string Description,
    TicketSource Source = TicketSource.Manual,
    TicketPriority? Priority = null,
    Guid? CategoryId = null,
    Guid? RequesterEmployeeId = null,
    string? RequesterName = null,
    string? RequesterEmail = null,
    string? RequesterPhone = null,
    Guid? AssignedToUserId = null,
    Guid? AssetId = null,
    string? ExternalRef = null,
    string? ExternalThreadId = null,
    string? Tags = null);

public record AddCommentRequest(
    string Body,
    bool IsInternal = false,
    TicketSource Source = TicketSource.Manual,
    Guid? AuthorUserId = null,
    string? AuthorName = null,
    string? AuthorEmail = null,
    string? ExternalRef = null);

public interface ITicketService
{
    Task<Ticket> CreateAsync(Guid companyId, CreateTicketRequest request, CancellationToken ct = default);
    Task<TicketComment> AddCommentAsync(Guid ticketId, AddCommentRequest request, CancellationToken ct = default);
    Task<Ticket> ChangeStatusAsync(Guid ticketId, TicketStatus status, string? resolution = null, CancellationToken ct = default);
    Task<Ticket> AssignAsync(Guid ticketId, Guid? userId, CancellationToken ct = default);
    Task<Ticket> UpdateAsync(Guid ticketId, Action<Ticket> mutate, string changeDescription, CancellationToken ct = default);
    /// <summary>Busca un ticket abierto del mismo hilo externo, para que las respuestas no generen duplicados.</summary>
    Task<Ticket?> FindByExternalThreadAsync(Guid companyId, string threadId, CancellationToken ct = default);
}

public class TicketService(
    HelpdeskDbContext db,
    INumberSequenceService sequences,
    ISlaCalculator slaCalculator,
    IWebhookDispatcher webhooks,
    ICurrentUser currentUser,
    ILogger<TicketService> logger) : ITicketService
{
    public async Task<Ticket> CreateAsync(Guid companyId, CreateTicketRequest request, CancellationToken ct = default)
    {
        var company = await db.Companies.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == companyId, ct)
            ?? throw new InvalidOperationException("Empresa no encontrada.");

        var category = request.CategoryId is { } categoryId
            ? await db.TicketCategories.IgnoreQueryFilters()
                .Include(c => c.SlaPolicy)
                .FirstOrDefaultAsync(c => c.Id == categoryId && c.CompanyId == companyId, ct)
            : null;

        var priority = request.Priority ?? category?.DefaultPriority ?? TicketPriority.Medium;
        var policy = category?.SlaPolicy ?? await ResolveDefaultPolicyAsync(companyId, priority, ct);
        var (number, sequence) = await sequences.NextTicketNumberAsync(company, ct);

        var requester = request.RequesterEmployeeId is { } employeeId
            ? await db.Employees.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == employeeId && e.CompanyId == companyId, ct)
            : await MatchEmployeeByContactAsync(companyId, request.RequesterEmail, request.RequesterPhone, ct);

        var now = DateTimeOffset.UtcNow;
        var ticket = new Ticket
        {
            CompanyId = companyId,
            Number = number,
            Sequence = sequence,
            Subject = Truncate(request.Subject, 250),
            Description = request.Description,
            Status = TicketStatus.New,
            Priority = priority,
            Source = request.Source,
            CategoryId = category?.Id,
            RequesterEmployeeId = requester?.Id,
            RequesterName = request.RequesterName ?? requester?.FullName ?? "Sin identificar",
            RequesterEmail = request.RequesterEmail ?? requester?.Email,
            RequesterPhone = request.RequesterPhone ?? requester?.Phone,
            AssignedToUserId = request.AssignedToUserId ?? category?.DefaultAssigneeUserId,
            AssetId = request.AssetId,
            SlaPolicyId = policy?.Id,
            ExternalRef = request.ExternalRef,
            ExternalThreadId = request.ExternalThreadId,
            Tags = request.Tags
        };

        if (policy is not null)
        {
            ticket.FirstResponseDueAt = slaCalculator.AddWorkingMinutes(policy, now, policy.FirstResponseMinutes, company.TimeZoneId);
            ticket.ResolutionDueAt = slaCalculator.AddWorkingMinutes(policy, now, policy.ResolutionMinutes, company.TimeZoneId);
        }

        db.Tickets.Add(ticket);
        db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            Type = "created",
            Description = $"Ticket creado desde {DescribeSource(request.Source)}",
            PerformedBy = currentUser.FullName ?? ticket.RequesterName
        });

        if (request.AssetId is { } assetId)
        {
            db.AssetEvents.Add(new AssetEvent
            {
                CompanyId = companyId,
                AssetId = assetId,
                Type = AssetEventType.TicketLinked,
                Description = $"Ticket {number}: {ticket.Subject}",
                TicketId = ticket.Id,
                PerformedBy = currentUser.FullName ?? ticket.RequesterName
            });
        }

        await db.SaveChangesAsync(ct);
        await webhooks.EnqueueAsync(companyId, WebhookEventType.TicketCreated, ToPayload(ticket), ct);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Ticket {Number} creado ({Source}) para la empresa {CompanyId}", number, request.Source, companyId);
        return ticket;
    }

    public async Task<TicketComment> AddCommentAsync(Guid ticketId, AddCommentRequest request, CancellationToken ct = default)
    {
        var ticket = await db.Tickets.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw new InvalidOperationException("Ticket no encontrado.");

        var comment = new TicketComment
        {
            TicketId = ticket.Id,
            Body = request.Body,
            IsInternal = request.IsInternal,
            Source = request.Source,
            AuthorUserId = request.AuthorUserId ?? currentUser.UserId,
            AuthorName = request.AuthorName ?? currentUser.FullName ?? ticket.RequesterName,
            AuthorEmail = request.AuthorEmail ?? currentUser.Email,
            ExternalRef = request.ExternalRef
        };
        db.TicketComments.Add(comment);

        // La primera respuesta pública de un agente detiene el reloj de primera respuesta.
        var isAgentReply = !request.IsInternal && comment.AuthorUserId is not null;
        if (isAgentReply && ticket.FirstRespondedAt is null)
        {
            ticket.FirstRespondedAt = DateTimeOffset.UtcNow;
            ticket.FirstResponseBreached = ticket.FirstResponseDueAt is { } due && ticket.FirstRespondedAt > due;
        }

        if (ticket.Status == TicketStatus.New && isAgentReply) ticket.Status = TicketStatus.Open;
        // Una respuesta del solicitante sobre un ticket resuelto lo reabre.
        if (ticket.Status is TicketStatus.Resolved or TicketStatus.Closed && !isAgentReply && !request.IsInternal)
        {
            ticket.Status = TicketStatus.Open;
            ticket.ResolvedAt = null;
            ticket.ClosedAt = null;
        }

        await db.SaveChangesAsync(ct);
        await webhooks.EnqueueAsync(ticket.CompanyId, WebhookEventType.TicketCommented, new
        {
            ticketId = ticket.Id,
            number = ticket.Number,
            author = comment.AuthorName,
            isInternal = comment.IsInternal,
            body = comment.Body
        }, ct);
        await db.SaveChangesAsync(ct);

        return comment;
    }

    public async Task<Ticket> ChangeStatusAsync(Guid ticketId, TicketStatus status, string? resolution = null, CancellationToken ct = default)
    {
        var ticket = await db.Tickets.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw new InvalidOperationException("Ticket no encontrado.");

        var previous = ticket.Status;
        if (previous == status) return ticket;

        ticket.Status = status;
        if (resolution is not null) ticket.Resolution = resolution;

        switch (status)
        {
            case TicketStatus.Resolved:
                ticket.ResolvedAt = DateTimeOffset.UtcNow;
                ticket.ResolutionBreached = ticket.ResolutionDueAt is { } due && ticket.ResolvedAt > due;
                break;
            case TicketStatus.Closed:
                ticket.ClosedAt = DateTimeOffset.UtcNow;
                ticket.ResolvedAt ??= ticket.ClosedAt;
                break;
            case TicketStatus.Open or TicketStatus.Pending or TicketStatus.OnHold or TicketStatus.New:
                ticket.ResolvedAt = null;
                ticket.ClosedAt = null;
                break;
        }

        db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            Type = "status",
            Description = $"Estado: {previous} → {status}",
            OldValue = previous.ToString(),
            NewValue = status.ToString(),
            PerformedBy = currentUser.FullName
        });

        await db.SaveChangesAsync(ct);

        await webhooks.EnqueueAsync(ticket.CompanyId, WebhookEventType.TicketStatusChanged, ToPayload(ticket), ct);
        if (status == TicketStatus.Resolved)
            await webhooks.EnqueueAsync(ticket.CompanyId, WebhookEventType.TicketResolved, ToPayload(ticket), ct);
        if (status == TicketStatus.Closed)
            await webhooks.EnqueueAsync(ticket.CompanyId, WebhookEventType.TicketClosed, ToPayload(ticket), ct);
        await db.SaveChangesAsync(ct);

        return ticket;
    }

    public async Task<Ticket> AssignAsync(Guid ticketId, Guid? userId, CancellationToken ct = default)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw new InvalidOperationException("Ticket no encontrado.");

        var previous = ticket.AssignedToUserId;
        ticket.AssignedToUserId = userId;
        if (ticket.Status == TicketStatus.New && userId is not null) ticket.Status = TicketStatus.Open;

        var assigneeName = userId is null
            ? "sin asignar"
            : await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "desconocido";

        db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            Type = "assignment",
            Description = $"Asignado a {assigneeName}",
            OldValue = previous?.ToString(),
            NewValue = userId?.ToString(),
            PerformedBy = currentUser.FullName
        });

        await db.SaveChangesAsync(ct);
        await webhooks.EnqueueAsync(ticket.CompanyId, WebhookEventType.TicketUpdated, ToPayload(ticket), ct);
        await db.SaveChangesAsync(ct);
        return ticket;
    }

    public async Task<Ticket> UpdateAsync(Guid ticketId, Action<Ticket> mutate, string changeDescription, CancellationToken ct = default)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw new InvalidOperationException("Ticket no encontrado.");

        mutate(ticket);
        db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            Type = "updated",
            Description = changeDescription,
            PerformedBy = currentUser.FullName
        });

        await db.SaveChangesAsync(ct);
        await webhooks.EnqueueAsync(ticket.CompanyId, WebhookEventType.TicketUpdated, ToPayload(ticket), ct);
        await db.SaveChangesAsync(ct);
        return ticket;
    }

    public Task<Ticket?> FindByExternalThreadAsync(Guid companyId, string threadId, CancellationToken ct = default) =>
        db.Tickets.IgnoreQueryFilters()
            .Where(t => t.CompanyId == companyId
                     && t.ExternalThreadId == threadId
                     && t.Status != TicketStatus.Closed
                     && t.Status != TicketStatus.Cancelled)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(ct);

    private async Task<SlaPolicy?> ResolveDefaultPolicyAsync(Guid companyId, TicketPriority priority, CancellationToken ct)
    {
        var policies = await db.SlaPolicies.IgnoreQueryFilters()
            .Where(p => p.CompanyId == companyId && p.IsActive)
            .ToListAsync(ct);

        return policies.FirstOrDefault(p => p.Priority == priority) ?? policies.FirstOrDefault(p => p.IsDefault);
    }

    /// <summary>Enlaza el ticket con un empleado conocido cuando llega por correo o chat.</summary>
    private async Task<Employee?> MatchEmployeeByContactAsync(Guid companyId, string? email, string? phone, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(phone)) return null;

        var normalizedEmail = email?.Trim().ToLowerInvariant();
        var normalizedPhone = phone is null ? null : new string(phone.Where(char.IsDigit).ToArray());

        return await db.Employees.IgnoreQueryFilters()
            .Where(e => e.CompanyId == companyId && e.DeletedAt == null)
            .FirstOrDefaultAsync(e =>
                (normalizedEmail != null && e.Email != null && e.Email.ToLower() == normalizedEmail) ||
                (normalizedPhone != null && normalizedPhone.Length >= 7 && e.Phone != null && e.Phone.EndsWith(normalizedPhone)), ct);
    }

    private static object ToPayload(Ticket t) => new
    {
        ticketId = t.Id,
        number = t.Number,
        subject = t.Subject,
        status = t.Status.ToString(),
        priority = t.Priority.ToString(),
        source = t.Source.ToString(),
        requester = t.RequesterName,
        requesterEmail = t.RequesterEmail,
        assignedToUserId = t.AssignedToUserId,
        assetId = t.AssetId,
        createdAt = t.CreatedAt,
        resolutionDueAt = t.ResolutionDueAt
    };

    private static string DescribeSource(TicketSource source) => source switch
    {
        TicketSource.Portal => "el portal de autoservicio",
        TicketSource.Email => "correo electrónico",
        TicketSource.Api => "la API pública",
        TicketSource.Telegram => "Telegram",
        TicketSource.WhatsApp => "WhatsApp",
        TicketSource.Phone => "una llamada",
        TicketSource.Monitoring => "monitoreo automático",
        _ => "el panel interno"
    };

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
