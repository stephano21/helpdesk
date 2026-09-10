using System.Text.RegularExpressions;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace Helpdesk.Infrastructure.Workers;

/// <summary>
/// Revisa los buzones IMAP configurados y convierte cada correo nuevo en ticket.
/// Si el asunto trae el número de un ticket abierto, o el correo responde a un hilo conocido,
/// el mensaje se agrega como comentario en vez de abrir un ticket duplicado.
/// </summary>
public partial class EmailIngestionWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<EmailIngestionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(60);

    [GeneratedRegex(@"\[?([A-Z]{2,6}-[A-Z]{2,4}-\d{4}-\d{3,6})\]?", RegexOptions.IgnoreCase)]
    private static partial Regex TicketNumberPattern { get; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await PollAccountsAsync(stoppingToken); }
            catch (Exception ex) { logger.LogError(ex, "Error en la ingesta de correo"); }

            try { await Task.Delay(PollInterval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task PollAccountsAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetBypass(true);
        var db = scope.ServiceProvider.GetRequiredService<HelpdeskDbContext>();

        var accounts = await db.InboundEmailAccounts.Where(a => a.IsActive).ToListAsync(ct);

        foreach (var account in accounts)
        {
            var due = account.LastSyncAt is null ||
                      DateTimeOffset.UtcNow - account.LastSyncAt > TimeSpan.FromSeconds(account.PollIntervalSeconds);
            if (!due) continue;

            try
            {
                var processed = await ProcessAccountAsync(scope.ServiceProvider, db, account, ct);
                account.LastSyncAt = DateTimeOffset.UtcNow;
                account.LastError = null;
                if (processed > 0)
                    logger.LogInformation("{Count} correo(s) procesados de {Mailbox}", processed, account.EmailAddress);
            }
            catch (Exception ex)
            {
                account.LastSyncAt = DateTimeOffset.UtcNow;
                account.LastError = ex.Message;
                logger.LogError(ex, "No se pudo sincronizar el buzón {Mailbox}", account.EmailAddress);
            }

            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<int> ProcessAccountAsync(
        IServiceProvider services, HelpdeskDbContext db, InboundEmailAccount account, CancellationToken ct)
    {
        var protector = services.GetRequiredService<ISecretProtector>();
        var tickets = services.GetRequiredService<ITicketService>();
        var storage = services.GetRequiredService<IFileStorage>();

        using var client = new ImapClient();
        await client.ConnectAsync(account.Host, account.Port,
            account.UseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable, ct);
        await client.AuthenticateAsync(account.Username, protector.Unprotect(account.PasswordEncrypted), ct);

        var folder = await client.GetFolderAsync(account.Folder, ct);
        await folder.OpenAsync(FolderAccess.ReadWrite, ct);

        var uids = await folder.SearchAsync(SearchQuery.NotSeen, ct);
        var processed = 0;

        foreach (var uid in uids.Take(50))
        {
            var message = await folder.GetMessageAsync(uid, ct);
            await IngestMessageAsync(db, tickets, storage, account, message, ct);
            if (account.MarkAsRead) await folder.AddFlagsAsync(uid, MessageFlags.Seen, true, ct);
            processed++;
        }

        await client.DisconnectAsync(true, ct);
        return processed;
    }

    private async Task IngestMessageAsync(
        HelpdeskDbContext db, ITicketService ticketService, IFileStorage storage,
        InboundEmailAccount account, MimeMessage message, CancellationToken ct)
    {
        var from = message.From.Mailboxes.FirstOrDefault();
        var subject = string.IsNullOrWhiteSpace(message.Subject) ? "(sin asunto)" : message.Subject;
        var body = ExtractBody(message);
        var threadId = message.References.FirstOrDefault() ?? message.InReplyTo ?? message.MessageId;

        var existing = await FindRelatedTicketAsync(db, ticketService, account.CompanyId, subject, threadId, ct);

        if (existing is not null)
        {
            var comment = await ticketService.AddCommentAsync(existing.Id, new AddCommentRequest(
                Body: body,
                IsInternal: false,
                Source: TicketSource.Email,
                AuthorName: from?.Name ?? from?.Address ?? "Remitente desconocido",
                AuthorEmail: from?.Address,
                ExternalRef: message.MessageId), ct);

            await SaveAttachmentsAsync(db, storage, account.CompanyId, message, existing.Id, comment.Id, ct);
            return;
        }

        var ticket = await ticketService.CreateAsync(account.CompanyId, new CreateTicketRequest(
            Subject: subject,
            Description: body,
            Source: TicketSource.Email,
            Priority: account.DefaultPriority,
            CategoryId: account.DefaultCategoryId,
            RequesterName: from?.Name ?? from?.Address,
            RequesterEmail: from?.Address,
            ExternalRef: message.MessageId,
            ExternalThreadId: message.MessageId), ct);

        await SaveAttachmentsAsync(db, storage, account.CompanyId, message, ticket.Id, null, ct);
    }

    /// <summary>Busca el ticket por número en el asunto y, si no aparece, por el hilo del correo.</summary>
    private static async Task<Ticket?> FindRelatedTicketAsync(
        HelpdeskDbContext db, ITicketService ticketService, Guid companyId, string subject, string? threadId, CancellationToken ct)
    {
        var match = TicketNumberPattern.Match(subject);
        if (match.Success)
        {
            var number = match.Groups[1].Value.ToUpperInvariant();
            var byNumber = await db.Tickets
                .FirstOrDefaultAsync(t => t.CompanyId == companyId && t.Number == number, ct);
            if (byNumber is not null) return byNumber;
        }

        return string.IsNullOrWhiteSpace(threadId)
            ? null
            : await ticketService.FindByExternalThreadAsync(companyId, threadId, ct);
    }

    private static async Task SaveAttachmentsAsync(
        HelpdeskDbContext db, IFileStorage storage, Guid companyId,
        MimeMessage message, Guid ticketId, Guid? commentId, CancellationToken ct)
    {
        foreach (var part in message.Attachments.OfType<MimePart>())
        {
            if (part.Content is null) continue;

            var fileName = part.FileName ?? $"adjunto-{Guid.CreateVersion7():N}";
            using var memory = new MemoryStream();
            await part.Content.DecodeToAsync(memory, ct);
            memory.Position = 0;

            var path = await storage.SaveAsync(memory, Path.Combine("tickets", companyId.ToString()), fileName, ct);
            db.Attachments.Add(new Attachment
            {
                CompanyId = companyId,
                TicketId = ticketId,
                TicketCommentId = commentId,
                FileName = fileName,
                ContentType = part.ContentType.MimeType,
                SizeBytes = memory.Length,
                StoragePath = path
            });
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Prefiere el texto plano; si sólo hay HTML lo convierte a texto legible.</summary>
    private static string ExtractBody(MimeMessage message)
    {
        if (!string.IsNullOrWhiteSpace(message.TextBody)) return message.TextBody.Trim();
        if (string.IsNullOrWhiteSpace(message.HtmlBody)) return "(mensaje sin contenido)";

        var text = Regex.Replace(message.HtmlBody, "<br\\s*/?>|</p>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", string.Empty);
        return System.Net.WebUtility.HtmlDecode(text).Trim();
    }
}
