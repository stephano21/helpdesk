using System.Security.Cryptography;
using Helpdesk.Api.Auth;
using Helpdesk.Api.Contracts;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Options;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Helpdesk.Api.Endpoints;

public static class IntegrationEndpoints
{
    public static void MapIntegrationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/integrations").WithTags("Integraciones").RequireAuthorization(Policies.CompanyAdmin);

        group.MapGet("/api-keys", ListApiKeysAsync);
        group.MapPost("/api-keys", CreateApiKeyAsync);
        group.MapDelete("/api-keys/{id:guid}", RevokeApiKeyAsync);

        group.MapGet("/webhooks", ListWebhooksAsync);
        group.MapPost("/webhooks", CreateWebhookAsync);
        group.MapPut("/webhooks/{id:guid}", UpdateWebhookAsync);
        group.MapDelete("/webhooks/{id:guid}", DeleteWebhookAsync);
        group.MapGet("/webhooks/{id:guid}/deliveries", ListDeliveriesAsync);
        group.MapGet("/webhooks/events", ListEventTypes);

        group.MapGet("/inbound-email", ListInboundEmailAsync);
        group.MapPost("/inbound-email", CreateInboundEmailAsync);
        group.MapPut("/inbound-email/{id:guid}", UpdateInboundEmailAsync);
        group.MapDelete("/inbound-email/{id:guid}", DeleteInboundEmailAsync);

        group.MapGet("/outbound-email", GetOutboundEmailAsync);
        group.MapPut("/outbound-email", UpsertOutboundEmailAsync);

        group.MapGet("/chat", ListChatAsync);
        group.MapPost("/chat", CreateChatAsync);
        group.MapPut("/chat/{id:guid}", UpdateChatAsync);
        group.MapDelete("/chat/{id:guid}", DeleteChatAsync);
    }

    // ---------- Claves de API ----------

    private static async Task<IResult> ListApiKeysAsync(HelpdeskDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.ApiKeys.AsNoTracking()
            .OrderByDescending(k => k.CreatedAt)
            .Select(k => new ApiKeyDto(k.Id, k.Name, k.Prefix, k.Scopes, k.IsActive, k.ExpiresAt, k.LastUsedAt, k.CreatedAt))
            .ToListAsync(ct));

    /// <summary>Genera la clave, guarda sólo su hash y la devuelve en claro una única vez.</summary>
    private static async Task<IResult> CreateApiKeyAsync(CreateApiKeyRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace("+", "").Replace("/", "").Replace("=", "");
        var plainKey = $"hd_{secret}";

        var apiKey = new ApiKey
        {
            Name = request.Name.Trim(),
            Prefix = plainKey[..10],
            KeyHash = ApiKeyAuthenticationHandler.HashKey(plainKey),
            Scopes = request.Scopes,
            ExpiresAt = request.ExpiresAt
        };

        db.ApiKeys.Add(apiKey);
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(new CreateApiKeyResponse(
            new ApiKeyDto(apiKey.Id, apiKey.Name, apiKey.Prefix, apiKey.Scopes, apiKey.IsActive,
                apiKey.ExpiresAt, apiKey.LastUsedAt, apiKey.CreatedAt),
            plainKey));
    }

    private static async Task<IResult> RevokeApiKeyAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var apiKey = await db.ApiKeys.FirstOrDefaultAsync(k => k.Id == id, ct);
        if (apiKey is null) return TypedResults.NotFound();

        apiKey.IsActive = false;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    // ---------- Webhooks ----------

    private static IResult ListEventTypes() =>
        TypedResults.Ok(Enum.GetValues<WebhookEventType>().Select(e => new { name = e.ToString(), value = (int)e }));

    private static async Task<IResult> ListWebhooksAsync(HelpdeskDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.WebhookSubscriptions.AsNoTracking()
            .OrderBy(w => w.Name)
            .Select(w => new WebhookDto(w.Id, w.Name, w.Url, w.Events, w.IsActive, w.MaxAttempts, w.LastSuccessAt, w.LastError))
            .ToListAsync(ct));

    private static async Task<IResult> CreateWebhookAsync(UpsertWebhookRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return TypedResults.Problem("La URL del webhook debe ser absoluta y usar HTTPS.", statusCode: 400);

        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var webhook = new WebhookSubscription
        {
            Name = request.Name.Trim(),
            Url = request.Url,
            Secret = secret,
            Events = string.Join(',', request.Events.Select(e => e.ToString())),
            IsActive = request.IsActive,
            MaxAttempts = request.MaxAttempts
        };

        db.WebhookSubscriptions.Add(webhook);
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(new CreateWebhookResponse(
            new WebhookDto(webhook.Id, webhook.Name, webhook.Url, webhook.Events, webhook.IsActive,
                webhook.MaxAttempts, webhook.LastSuccessAt, webhook.LastError),
            secret));
    }

    private static async Task<IResult> UpdateWebhookAsync(
        Guid id, UpsertWebhookRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        var webhook = await db.WebhookSubscriptions.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (webhook is null) return TypedResults.NotFound();

        webhook.Name = request.Name.Trim();
        webhook.Url = request.Url;
        webhook.Events = string.Join(',', request.Events.Select(e => e.ToString()));
        webhook.IsActive = request.IsActive;
        webhook.MaxAttempts = request.MaxAttempts;

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> DeleteWebhookAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var webhook = await db.WebhookSubscriptions.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (webhook is null) return TypedResults.NotFound();

        db.WebhookSubscriptions.Remove(webhook);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ListDeliveriesAsync(Guid id, HelpdeskDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.WebhookDeliveries.AsNoTracking()
            .Where(d => d.SubscriptionId == id)
            .OrderByDescending(d => d.CreatedAt)
            .Take(100)
            .Select(d => new WebhookDeliveryDto(
                d.Id, d.EventType, d.Attempts, d.Succeeded, d.StatusCode, d.Error, d.CreatedAt, d.DeliveredAt))
            .ToListAsync(ct));

    // ---------- Correo entrante y saliente ----------

    private static async Task<IResult> ListInboundEmailAsync(HelpdeskDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.InboundEmailAccounts.AsNoTracking()
            .Select(a => new InboundEmailDto(
                a.Id, a.Name, a.EmailAddress, a.Host, a.Port, a.UseSsl, a.Username, a.Folder,
                a.PollIntervalSeconds, a.DefaultCategoryId, a.DefaultPriority, a.MarkAsRead,
                a.IsActive, a.LastSyncAt, a.LastError))
            .ToListAsync(ct));

    private static async Task<IResult> CreateInboundEmailAsync(
        UpsertInboundEmailRequest request, HelpdeskDbContext db, ISecretProtector protector, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Password))
            return TypedResults.Problem("La contraseña del buzón es obligatoria.", statusCode: 400);

        var account = new InboundEmailAccount { PasswordEncrypted = protector.Protect(request.Password) };
        ApplyInbound(account, request);
        db.InboundEmailAccounts.Add(account);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/integrations/inbound-email/{account.Id}", new { account.Id });
    }

    private static async Task<IResult> UpdateInboundEmailAsync(
        Guid id, UpsertInboundEmailRequest request, HelpdeskDbContext db, ISecretProtector protector, CancellationToken ct)
    {
        var account = await db.InboundEmailAccounts.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null) return TypedResults.NotFound();

        ApplyInbound(account, request);
        // Contraseña vacía = conservar la actual.
        if (!string.IsNullOrWhiteSpace(request.Password))
            account.PasswordEncrypted = protector.Protect(request.Password);

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> DeleteInboundEmailAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var account = await db.InboundEmailAccounts.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null) return TypedResults.NotFound();

        db.InboundEmailAccounts.Remove(account);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> GetOutboundEmailAsync(HelpdeskDbContext db, CancellationToken ct)
    {
        var settings = await db.OutboundEmailSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        return settings is null
            ? TypedResults.Ok<OutboundEmailDto?>(null)
            : TypedResults.Ok<OutboundEmailDto?>(new OutboundEmailDto(
                settings.Id, settings.Host, settings.Port, settings.UseStartTls,
                settings.Username, settings.FromAddress, settings.FromName, settings.IsActive));
    }

    private static async Task<IResult> UpsertOutboundEmailAsync(
        UpsertOutboundEmailRequest request, HelpdeskDbContext db, ISecretProtector protector, CancellationToken ct)
    {
        var settings = await db.OutboundEmailSettings.FirstOrDefaultAsync(ct);
        if (settings is null)
        {
            settings = new OutboundEmailSettings();
            db.OutboundEmailSettings.Add(settings);
        }

        settings.Host = request.Host;
        settings.Port = request.Port;
        settings.UseStartTls = request.UseStartTls;
        settings.Username = request.Username;
        settings.FromAddress = request.FromAddress;
        settings.FromName = request.FromName;
        settings.IsActive = request.IsActive;
        if (!string.IsNullOrWhiteSpace(request.Password))
            settings.PasswordEncrypted = protector.Protect(request.Password);

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    // ---------- Chat (Telegram / WhatsApp) ----------

    private static async Task<IResult> ListChatAsync(
        HelpdeskDbContext db, IOptions<AppOptions> appOptions, CancellationToken ct)
    {
        var baseUrl = appOptions.Value.PublicApiUrl.TrimEnd('/');
        var items = await db.ChatIntegrations.AsNoTracking().ToListAsync(ct);

        return TypedResults.Ok(items.Select(c => new ChatIntegrationDto(
            c.Id, c.Provider, c.Name, c.PhoneNumberId, c.WebhookSlug,
            $"{baseUrl}/api/hooks/{c.Provider.ToString().ToLowerInvariant()}/{c.WebhookSlug}",
            c.DefaultCategoryId, c.DefaultPriority, c.IsActive, c.LastMessageAt, c.LastError)));
    }

    private static async Task<IResult> CreateChatAsync(
        UpsertChatIntegrationRequest request, HelpdeskDbContext db, ISecretProtector protector,
        IOptions<AppOptions> appOptions, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.AccessToken))
            return TypedResults.Problem("El token de acceso del bot es obligatorio.", statusCode: 400);

        var integration = new ChatIntegration
        {
            Provider = request.Provider,
            Name = request.Name.Trim(),
            AccessTokenEncrypted = protector.Protect(request.AccessToken),
            PhoneNumberId = request.PhoneNumberId,
            VerifyToken = string.IsNullOrWhiteSpace(request.VerifyToken)
                ? Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))
                : request.VerifyToken,
            WebhookSlug = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12)),
            DefaultCategoryId = request.DefaultCategoryId,
            DefaultPriority = request.DefaultPriority,
            IsActive = request.IsActive
        };

        db.ChatIntegrations.Add(integration);
        await db.SaveChangesAsync(ct);

        var baseUrl = appOptions.Value.PublicApiUrl.TrimEnd('/');
        return TypedResults.Ok(new
        {
            integration.Id,
            integration.WebhookSlug,
            integration.VerifyToken,
            webhookUrl = $"{baseUrl}/api/hooks/{integration.Provider.ToString().ToLowerInvariant()}/{integration.WebhookSlug}"
        });
    }

    private static async Task<IResult> UpdateChatAsync(
        Guid id, UpsertChatIntegrationRequest request, HelpdeskDbContext db, ISecretProtector protector, CancellationToken ct)
    {
        var integration = await db.ChatIntegrations.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (integration is null) return TypedResults.NotFound();

        integration.Name = request.Name.Trim();
        integration.PhoneNumberId = request.PhoneNumberId;
        integration.DefaultCategoryId = request.DefaultCategoryId;
        integration.DefaultPriority = request.DefaultPriority;
        integration.IsActive = request.IsActive;
        if (!string.IsNullOrWhiteSpace(request.VerifyToken)) integration.VerifyToken = request.VerifyToken;
        if (!string.IsNullOrWhiteSpace(request.AccessToken))
            integration.AccessTokenEncrypted = protector.Protect(request.AccessToken);

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> DeleteChatAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var integration = await db.ChatIntegrations.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (integration is null) return TypedResults.NotFound();

        db.ChatIntegrations.Remove(integration);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static void ApplyInbound(InboundEmailAccount account, UpsertInboundEmailRequest request)
    {
        account.Name = request.Name.Trim();
        account.EmailAddress = request.EmailAddress.Trim();
        account.Host = request.Host.Trim();
        account.Port = request.Port;
        account.UseSsl = request.UseSsl;
        account.Username = request.Username.Trim();
        account.Folder = request.Folder;
        account.PollIntervalSeconds = Math.Max(30, request.PollIntervalSeconds);
        account.DefaultCategoryId = request.DefaultCategoryId;
        account.DefaultPriority = request.DefaultPriority;
        account.MarkAsRead = request.MarkAsRead;
        account.IsActive = request.IsActive;
    }
}
