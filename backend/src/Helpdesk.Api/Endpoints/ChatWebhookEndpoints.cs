using System.Text.Json;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

/// <summary>
/// Webhooks entrantes de Telegram y WhatsApp Cloud API. Son públicos por definición;
/// lo que autentica la llamada es el slug secreto de la ruta y el verify token del proveedor.
/// Cada chat mantiene un hilo: el primer mensaje abre el ticket y los siguientes se agregan como comentarios.
/// </summary>
public static class ChatWebhookEndpoints
{
    public static void MapChatWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hooks").WithTags("Webhooks de chat").AllowAnonymous();

        group.MapPost("/telegram/{slug}", TelegramAsync);
        group.MapGet("/whatsapp/{slug}", VerifyWhatsApp);
        group.MapPost("/whatsapp/{slug}", WhatsAppAsync);
    }

    private static async Task<IResult> TelegramAsync(
        string slug, JsonElement payload, HelpdeskDbContext db, ITenantContext tenant,
        ITicketService tickets, ISecretProtector protector, IHttpClientFactory httpFactory,
        ILoggerFactory loggerFactory, CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("ChatWebhooks");
        var integration = await FindIntegrationAsync(db, tenant, slug, ChatProvider.Telegram, ct);
        if (integration is null) return TypedResults.NotFound();

        if (!payload.TryGetProperty("message", out var message) ||
            !message.TryGetProperty("text", out var textNode))
        {
            // Telegram reintenta si no recibe 200; los mensajes sin texto se descartan igual.
            return TypedResults.Ok(new { ignored = true });
        }

        var text = textNode.GetString() ?? string.Empty;
        var chatId = message.GetProperty("chat").GetProperty("id").ToString();
        var from = message.TryGetProperty("from", out var fromNode) ? fromNode : default;
        var senderName = BuildTelegramName(from) ?? $"Chat {chatId}";

        var (ticket, isNew) = await UpsertConversationAsync(
            db, tickets, integration, chatId, senderName, null, text, TicketSource.Telegram, ct);

        if (isNew)
        {
            await SendTelegramReplyAsync(httpFactory, protector, integration, chatId,
                $"Se registró su solicitud con el número {ticket.Number}. Le responderemos por este medio.",
                logger, ct);
        }

        integration.LastMessageAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new { ticket.Number, created = isNew });
    }

    /// <summary>Handshake de verificación que Meta exige al registrar la URL del webhook.</summary>
    private static async Task<IResult> VerifyWhatsApp(
        string slug, HttpContext http, HelpdeskDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var integration = await FindIntegrationAsync(db, tenant, slug, ChatProvider.WhatsApp, ct);
        if (integration is null) return TypedResults.NotFound();

        var mode = http.Request.Query["hub.mode"].ToString();
        var token = http.Request.Query["hub.verify_token"].ToString();
        var challenge = http.Request.Query["hub.challenge"].ToString();

        return mode == "subscribe" && token == integration.VerifyToken
            ? TypedResults.Text(challenge)
            : TypedResults.Forbid();
    }

    private static async Task<IResult> WhatsAppAsync(
        string slug, JsonElement payload, HelpdeskDbContext db, ITenantContext tenant,
        ITicketService tickets, ISecretProtector protector, IHttpClientFactory httpFactory,
        ILoggerFactory loggerFactory, CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("ChatWebhooks");
        var integration = await FindIntegrationAsync(db, tenant, slug, ChatProvider.WhatsApp, ct);
        if (integration is null) return TypedResults.NotFound();

        var processed = 0;

        foreach (var entry in EnumerateArray(payload, "entry"))
        foreach (var change in EnumerateArray(entry, "changes"))
        {
            if (!change.TryGetProperty("value", out var value)) continue;

            var contactName = value.TryGetProperty("contacts", out var contacts) && contacts.GetArrayLength() > 0
                ? contacts[0].TryGetProperty("profile", out var profile) && profile.TryGetProperty("name", out var nameNode)
                    ? nameNode.GetString()
                    : null
                : null;

            foreach (var msg in EnumerateArray(value, "messages"))
            {
                if (!msg.TryGetProperty("text", out var textNode) ||
                    !textNode.TryGetProperty("body", out var bodyNode)) continue;

                var phone = msg.GetProperty("from").GetString() ?? "desconocido";
                var text = bodyNode.GetString() ?? string.Empty;

                var (ticket, isNew) = await UpsertConversationAsync(
                    db, tickets, integration, phone, contactName ?? phone, phone, text, TicketSource.WhatsApp, ct);

                if (isNew)
                {
                    await SendWhatsAppReplyAsync(httpFactory, protector, integration, phone,
                        $"Se registró su solicitud con el número {ticket.Number}. Le responderemos por este medio.",
                        logger, ct);
                }

                processed++;
            }
        }

        integration.LastMessageAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new { processed });
    }

    /// <summary>Continúa el hilo abierto del chat o abre un ticket nuevo si no hay ninguno.</summary>
    private static async Task<(Ticket Ticket, bool IsNew)> UpsertConversationAsync(
        HelpdeskDbContext db, ITicketService tickets, ChatIntegration integration,
        string threadId, string senderName, string? phone, string text, TicketSource source, CancellationToken ct)
    {
        var scopedThreadId = $"{source.ToString().ToLowerInvariant()}:{threadId}";
        var existing = await tickets.FindByExternalThreadAsync(integration.CompanyId, scopedThreadId, ct);

        if (existing is not null)
        {
            await tickets.AddCommentAsync(existing.Id, new AddCommentRequest(
                Body: text, IsInternal: false, Source: source, AuthorName: senderName), ct);
            return (existing, false);
        }

        var subject = text.Length <= 80 ? text : text[..80] + "…";
        var ticket = await tickets.CreateAsync(integration.CompanyId, new CreateTicketRequest(
            Subject: string.IsNullOrWhiteSpace(subject) ? $"Solicitud por {source}" : subject,
            Description: text,
            Source: source,
            Priority: integration.DefaultPriority,
            CategoryId: integration.DefaultCategoryId,
            RequesterName: senderName,
            RequesterPhone: phone,
            ExternalRef: scopedThreadId,
            ExternalThreadId: scopedThreadId), ct);

        return (ticket, true);
    }

    private static async Task<ChatIntegration?> FindIntegrationAsync(
        HelpdeskDbContext db, ITenantContext tenant, string slug, ChatProvider provider, CancellationToken ct)
    {
        // El webhook llega sin sesión, así que la empresa se resuelve desde el propio slug.
        tenant.SetBypass(true);
        var integration = await db.ChatIntegrations
            .FirstOrDefaultAsync(c => c.WebhookSlug == slug && c.Provider == provider && c.IsActive, ct);

        if (integration is not null) tenant.SetCompany(integration.CompanyId);
        return integration;
    }

    private static async Task SendTelegramReplyAsync(
        IHttpClientFactory httpFactory, ISecretProtector protector, ChatIntegration integration,
        string chatId, string text, ILogger logger, CancellationToken ct)
    {
        try
        {
            var token = protector.Unprotect(integration.AccessTokenEncrypted);
            var client = httpFactory.CreateClient("chat");
            var response = await client.PostAsJsonAsync(
                $"https://api.telegram.org/bot{token}/sendMessage",
                new { chat_id = chatId, text }, ct);

            if (!response.IsSuccessStatusCode)
                integration.LastError = $"Telegram respondió {(int)response.StatusCode}";
        }
        catch (Exception ex)
        {
            integration.LastError = ex.Message;
            logger.LogWarning(ex, "No se pudo responder por Telegram al chat {ChatId}", chatId);
        }
    }

    private static async Task SendWhatsAppReplyAsync(
        IHttpClientFactory httpFactory, ISecretProtector protector, ChatIntegration integration,
        string toPhone, string text, ILogger logger, CancellationToken ct)
    {
        try
        {
            var token = protector.Unprotect(integration.AccessTokenEncrypted);
            var client = httpFactory.CreateClient("chat");

            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://graph.facebook.com/v21.0/{integration.PhoneNumberId}/messages")
            {
                Content = JsonContent.Create(new
                {
                    messaging_product = "whatsapp",
                    to = toPhone,
                    type = "text",
                    text = new { body = text }
                })
            };
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                integration.LastError = $"WhatsApp respondió {(int)response.StatusCode}";
        }
        catch (Exception ex)
        {
            integration.LastError = ex.Message;
            logger.LogWarning(ex, "No se pudo responder por WhatsApp a {Phone}", toPhone);
        }
    }

    private static IEnumerable<JsonElement> EnumerateArray(JsonElement parent, string propertyName) =>
        parent.ValueKind == JsonValueKind.Object &&
        parent.TryGetProperty(propertyName, out var array) &&
        array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray()
            : [];

    private static string? BuildTelegramName(JsonElement from)
    {
        if (from.ValueKind != JsonValueKind.Object) return null;

        var first = from.TryGetProperty("first_name", out var f) ? f.GetString() : null;
        var last = from.TryGetProperty("last_name", out var l) ? l.GetString() : null;
        var username = from.TryGetProperty("username", out var u) ? u.GetString() : null;

        var name = string.Join(' ', new[] { first, last }.Where(p => !string.IsNullOrWhiteSpace(p)));
        return string.IsNullOrWhiteSpace(name) ? username : name;
    }
}
