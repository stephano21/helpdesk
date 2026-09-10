using Helpdesk.Api.Auth;
using Helpdesk.Api.Common;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

/// <summary>
/// API pública para sistemas externos (monitoreo, ERP, formularios propios).
/// Se autentica con la cabecera <c>X-Api-Key</c>; la empresa se deduce de la clave.
/// </summary>
public static class PublicApiEndpoints
{
    public static void MapPublicApiEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/public/v1")
            .WithTags("API pública")
            .RequireAuthorization(Policies.ApiKeyRead);

        group.MapPost("/tickets", CreateTicketAsync).RequireAuthorization(Policies.ApiKeyWrite);
        group.MapGet("/tickets/{number}", GetTicketAsync);
        group.MapGet("/tickets", ListTicketsAsync);
        group.MapPost("/tickets/{number}/comments", AddCommentAsync).RequireAuthorization(Policies.ApiKeyWrite);
        group.MapGet("/assets", ListAssetsAsync);
        group.MapGet("/ping", (ITenantContext tenant) => Results.Ok(new { ok = true, companyId = tenant.CompanyId }));
    }

    /// <summary>
    /// Alta de ticket desde un sistema externo. <c>externalRef</c> hace la operación idempotente:
    /// si ya existe un ticket con esa referencia, se devuelve el existente en vez de duplicarlo.
    /// </summary>
    private static async Task<IResult> CreateTicketAsync(
        PublicCreateTicketRequest request, ITenantContext tenant, HelpdeskDbContext db,
        ITicketService tickets, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return TypedResults.Unauthorized();
        if (string.IsNullOrWhiteSpace(request.Subject))
            return TypedResults.Problem("El asunto es obligatorio.", statusCode: 400);

        if (!string.IsNullOrWhiteSpace(request.ExternalRef))
        {
            var existing = await db.Tickets.AsNoTracking()
                .FirstOrDefaultAsync(t => t.ExternalRef == request.ExternalRef, ct);
            if (existing is not null)
                return TypedResults.Ok(new { existing.Id, existing.Number, status = existing.Status.ToString(), duplicate = true });
        }

        var priority = Enum.TryParse<TicketPriority>(request.Priority, true, out var parsed) ? parsed : (TicketPriority?)null;
        var source = Enum.TryParse<TicketSource>(request.Source, true, out var parsedSource) ? parsedSource : TicketSource.Api;

        Guid? categoryId = null;
        if (!string.IsNullOrWhiteSpace(request.Category))
        {
            categoryId = await db.TicketCategories.AsNoTracking()
                .Where(c => c.Name.ToLower() == request.Category.ToLower())
                .Select(c => (Guid?)c.Id)
                .FirstOrDefaultAsync(ct);
        }

        Guid? assetId = null;
        if (!string.IsNullOrWhiteSpace(request.AssetTag))
        {
            assetId = await db.Assets.AsNoTracking()
                .Where(a => a.AssetTag == request.AssetTag.ToUpperInvariant())
                .Select(a => (Guid?)a.Id)
                .FirstOrDefaultAsync(ct);
        }

        var ticket = await tickets.CreateAsync(companyId, new CreateTicketRequest(
            Subject: request.Subject,
            Description: request.Description ?? string.Empty,
            Source: source,
            Priority: priority,
            CategoryId: categoryId,
            RequesterName: request.RequesterName,
            RequesterEmail: request.RequesterEmail,
            RequesterPhone: request.RequesterPhone,
            AssetId: assetId,
            ExternalRef: request.ExternalRef,
            ExternalThreadId: request.ExternalRef,
            Tags: request.Tags), ct);

        return TypedResults.Created($"/api/public/v1/tickets/{ticket.Number}",
            new { ticket.Id, ticket.Number, status = ticket.Status.ToString(), duplicate = false });
    }

    private static async Task<IResult> GetTicketAsync(string number, HelpdeskDbContext db, CancellationToken ct)
    {
        var ticket = await db.Tickets.AsNoTracking()
            .Include(t => t.Comments)
            .FirstOrDefaultAsync(t => t.Number == number.ToUpperInvariant(), ct);

        if (ticket is null) return TypedResults.NotFound();

        return TypedResults.Ok(new
        {
            ticket.Id,
            ticket.Number,
            ticket.Subject,
            ticket.Description,
            status = ticket.Status.ToString(),
            priority = ticket.Priority.ToString(),
            source = ticket.Source.ToString(),
            requester = ticket.RequesterName,
            ticket.RequesterEmail,
            ticket.CreatedAt,
            ticket.ResolvedAt,
            ticket.ResolutionDueAt,
            ticket.Resolution,
            comments = ticket.Comments
                .Where(c => !c.IsInternal)
                .OrderBy(c => c.CreatedAt)
                .Select(c => new { c.AuthorName, c.Body, c.CreatedAt })
        });
    }

    private static async Task<IResult> ListTicketsAsync(
        HelpdeskDbContext db, string? status, int? page, int? pageSize, CancellationToken ct)
    {
        var (currentPage, size) = Paging.Normalize(page, pageSize);
        var query = db.Tickets.AsNoTracking();

        if (Enum.TryParse<TicketStatus>(status, true, out var parsed))
            query = query.Where(t => t.Status == parsed);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((currentPage - 1) * size)
            .Take(size)
            .Select(t => new
            {
                t.Id,
                t.Number,
                t.Subject,
                status = t.Status.ToString(),
                priority = t.Priority.ToString(),
                requester = t.RequesterName,
                t.CreatedAt
            })
            .ToListAsync(ct);

        return TypedResults.Ok(new { items, total, page = currentPage, pageSize = size });
    }

    private static async Task<IResult> ListAssetsAsync(
        HelpdeskDbContext db, string? status, int? page, int? pageSize, CancellationToken ct)
    {
        var (currentPage, size) = Paging.Normalize(page, pageSize);
        var query = db.Assets.AsNoTracking();

        if (Enum.TryParse<AssetStatus>(status, true, out var parsed))
            query = query.Where(a => a.Status == parsed);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(a => a.AssetTag)
            .Skip((currentPage - 1) * size)
            .Take(size)
            .Select(a => new
            {
                a.Id,
                a.AssetTag,
                a.Name,
                category = a.Category.Name,
                a.SerialNumber,
                status = a.Status.ToString(),
                condition = a.Condition.ToString(),
                assignedTo = a.CurrentAssignment != null ? a.CurrentAssignment.Employee.FullName : null
            })
            .ToListAsync(ct);

        return TypedResults.Ok(new { items, total, page = currentPage, pageSize = size });
    }

    private static async Task<IResult> AddCommentAsync(
        string number, PublicCommentRequest request, HelpdeskDbContext db, ITicketService tickets, CancellationToken ct)
    {
        var ticket = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Number == number.ToUpperInvariant(), ct);
        if (ticket is null) return TypedResults.NotFound();

        var comment = await tickets.AddCommentAsync(ticket.Id, new AddCommentRequest(
            Body: request.Body,
            IsInternal: request.IsInternal,
            Source: TicketSource.Api,
            AuthorName: request.AuthorName ?? "Sistema externo",
            AuthorEmail: request.AuthorEmail), ct);

        return TypedResults.Ok(new { comment.Id });
    }
}

public record PublicCreateTicketRequest(
    string Subject,
    string? Description = null,
    string? Priority = null,
    string? Category = null,
    string? RequesterName = null,
    string? RequesterEmail = null,
    string? RequesterPhone = null,
    string? AssetTag = null,
    string? Source = null,
    string? ExternalRef = null,
    string? Tags = null);

public record PublicCommentRequest(string Body, string? AuthorName = null, string? AuthorEmail = null, bool IsInternal = false);
