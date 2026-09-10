using Helpdesk.Domain.Entities;
using Helpdesk.Infrastructure.Persistence;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace Helpdesk.Infrastructure.Services;

/// <summary>Envío de correo saliente usando la configuración SMTP de cada empresa.</summary>
public interface IEmailSender
{
    Task<bool> SendAsync(Guid companyId, string to, string subject, string htmlBody, string? inReplyTo = null, CancellationToken ct = default);
}

public class SmtpEmailSender(
    HelpdeskDbContext db,
    ISecretProtector protector,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task<bool> SendAsync(
        Guid companyId, string to, string subject, string htmlBody, string? inReplyTo = null, CancellationToken ct = default)
    {
        var settings = await db.OutboundEmailSettings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.CompanyId == companyId && s.IsActive, ct);

        if (settings is null)
        {
            logger.LogDebug("La empresa {CompanyId} no tiene SMTP configurado; se omite el envío a {To}", companyId, to);
            return false;
        }

        try
        {
            var message = BuildMessage(settings, to, subject, htmlBody, inReplyTo);

            using var client = new SmtpClient();
            await client.ConnectAsync(settings.Host, settings.Port,
                settings.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto, ct);

            if (!string.IsNullOrWhiteSpace(settings.Username))
                await client.AuthenticateAsync(settings.Username, protector.Unprotect(settings.PasswordEncrypted), ct);

            await client.SendAsync(message, ct);
            await client.DisconnectAsync(true, ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fallo al enviar correo a {To} de la empresa {CompanyId}", to, companyId);
            return false;
        }
    }

    private static MimeMessage BuildMessage(
        OutboundEmailSettings settings, string to, string subject, string htmlBody, string? inReplyTo)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        if (!string.IsNullOrWhiteSpace(inReplyTo))
        {
            message.InReplyTo = inReplyTo;
            message.References.Add(inReplyTo);
        }

        return message;
    }
}
