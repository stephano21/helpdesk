using Helpdesk.Api.Auth;
using Helpdesk.Api.Common;
using Helpdesk.Api.Contracts;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Options;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Helpdesk.Api.Endpoints;

public static class TicketEndpoints
{
    public static void MapTicketEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tickets").WithTags("Tickets").RequireAuthorization(Policies.Member);

        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(Policies.Technician);
        group.MapPost("/{id:guid}/comments", AddCommentAsync);
        group.MapPost("/{id:guid}/status", ChangeStatusAsync).RequireAuthorization(Policies.Technician);
        group.MapPost("/{id:guid}/assign", AssignAsync).RequireAuthorization(Policies.Technician);
        group.MapPost("/{id:guid}/attachments", UploadAttachmentAsync).DisableAntiforgery();
        group.MapGet("/attachments/{attachmentId:guid}", DownloadAttachmentAsync);

        var categories = app.MapGroup("/api/ticket-categories").WithTags("Tickets").RequireAuthorization(Policies.Member);
        categories.MapGet("/", ListCategoriesAsync);
        categories.MapPost("/", CreateCategoryAsync).RequireAuthorization(Policies.CompanyAdmin);
        categories.MapPut("/{id:guid}", UpdateCategoryAsync).RequireAuthorization(Policies.CompanyAdmin);

        var sla = app.MapGroup("/api/sla-policies").WithTags("Tickets").RequireAuthorization(Policies.Technician);
        sla.MapGet("/", ListSlaAsync);
        sla.MapPost("/", CreateSlaAsync).RequireAuthorization(Policies.CompanyAdmin);
        sla.MapPut("/{id:guid}", UpdateSlaAsync).RequireAuthorization(Policies.CompanyAdmin);
    }

    private static async Task<IResult> ListAsync(
        HttpContext http, HelpdeskDbContext db, ICurrentUser currentUser,
        TicketStatus? status, TicketPriority? priority, Guid? categoryId, Guid? assignedToUserId,
        Guid? requesterEmployeeId, Guid? assetId, string? search, bool? onlyOpen, bool? mine,
        int? page, int? pageSize, CancellationToken ct)
    {
        var (currentPage, size) = Paging.Normalize(page, pageSize);
        var query = db.Tickets.AsNoTracking();

        // Un empleado del portal sólo ve los tickets que él mismo abrió.
        if (currentUser.CompanyRole == nameof(CompanyRole.Employee) && !currentUser.IsSuperAdmin)
        {
            var employeeId = await db.Employees
                .Where(e => e.UserId == currentUser.UserId)
                .Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync(ct);

            query = query.Where(t => t.RequesterEmployeeId == employeeId ||
                                     t.RequesterEmail == currentUser.Email);
        }

        if (status is { } value) query = query.Where(t => t.Status == value);
        if (priority is { } p) query = query.Where(t => t.Priority == p);
        if (categoryId is { } category) query = query.Where(t => t.CategoryId == category);
        if (assignedToUserId is { } assignee) query = query.Where(t => t.AssignedToUserId == assignee);
        if (requesterEmployeeId is { } requester) query = query.Where(t => t.RequesterEmployeeId == requester);
        if (assetId is { } asset) query = query.Where(t => t.AssetId == asset);
        if (mine == true) query = query.Where(t => t.AssignedToUserId == currentUser.UserId);
        if (onlyOpen == true)
            query = query.Where(t => t.Status != TicketStatus.Closed && t.Status != TicketStatus.Cancelled);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(t =>
                EF.Functions.ILike(t.Number, term) ||
                EF.Functions.ILike(t.Subject, term) ||
                EF.Functions.ILike(t.Description, term) ||
                EF.Functions.ILike(t.RequesterName, term));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(t => t.Priority)
            .ThenByDescending(t => t.CreatedAt)
            .Skip((currentPage - 1) * size)
            .Take(size)
            .Select(t => new TicketListItem(
                t.Id, t.Number, t.Subject, t.Status, t.Priority, t.Source,
                t.Category != null ? t.Category.Name : null,
                t.Category != null ? t.Category.Color : null,
                t.RequesterName,
                t.AssignedToUser != null ? t.AssignedToUser.FullName : null,
                t.Asset != null ? t.Asset.AssetTag : null,
                t.CreatedAt, t.ResolutionDueAt, t.FirstResponseBreached, t.ResolutionBreached))
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<TicketListItem>(items, total, currentPage, size));
    }

    private static async Task<IResult> GetAsync(Guid id, HelpdeskDbContext db, ICurrentUser currentUser, CancellationToken ct)
    {
        var ticket = await db.Tickets.AsNoTracking()
            .Include(t => t.Category)
            .Include(t => t.AssignedToUser)
            .Include(t => t.Asset)
            .Include(t => t.Comments)
            .Include(t => t.Events)
            .Include(t => t.Attachments)
            .FirstOrDefaultAsync(t => t.Id == id, ct);

        if (ticket is null) return TypedResults.NotFound();

        var isEmployee = currentUser.CompanyRole == nameof(CompanyRole.Employee) && !currentUser.IsSuperAdmin;
        if (isEmployee)
        {
            var ownsTicket = ticket.RequesterEmail == currentUser.Email ||
                await db.Employees.AnyAsync(e => e.Id == ticket.RequesterEmployeeId && e.UserId == currentUser.UserId, ct);
            if (!ownsTicket) return TypedResults.Forbid();
        }

        // Las notas internas no salen hacia el portal del empleado.
        var comments = ticket.Comments
            .Where(c => !isEmployee || !c.IsInternal)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new TicketCommentDto(
                c.Id, c.Body, c.IsInternal, c.AuthorName, c.Source, c.CreatedAt,
                ticket.Attachments.Where(a => a.TicketCommentId == c.Id)
                    .Select(a => new AttachmentDto(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt)).ToList()))
            .ToList();

        return TypedResults.Ok(new TicketDto(
            ticket.Id, ticket.Number, ticket.Subject, ticket.Description, ticket.Status, ticket.Priority,
            ticket.Source, ticket.CategoryId, ticket.Category?.Name, ticket.RequesterEmployeeId, ticket.RequesterName,
            ticket.RequesterEmail, ticket.RequesterPhone, ticket.AssignedToUserId, ticket.AssignedToUser?.FullName,
            ticket.AssetId, ticket.Asset?.AssetTag, ticket.Asset?.Name, ticket.CreatedAt,
            ticket.FirstResponseDueAt, ticket.ResolutionDueAt, ticket.FirstRespondedAt,
            ticket.ResolvedAt, ticket.ClosedAt, ticket.FirstResponseBreached, ticket.ResolutionBreached,
            ticket.Resolution, ticket.Tags,
            comments,
            isEmployee
                ? []
                : ticket.Events.OrderBy(e => e.CreatedAt)
                    .Select(e => new TicketEventDto(e.Id, e.Type, e.Description, e.PerformedBy, e.CreatedAt)).ToList(),
            ticket.Attachments.Where(a => a.TicketCommentId == null)
                .Select(a => new AttachmentDto(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt)).ToList()));
    }

    private static async Task<IResult> CreateAsync(
        CreateTicketDto request, HttpContext http, HelpdeskDbContext db,
        ITicketService tickets, ICurrentUser currentUser, CancellationToken ct)
    {
        var companyId = http.User.CompanyId();
        var isEmployee = currentUser.CompanyRole == nameof(CompanyRole.Employee) && !currentUser.IsSuperAdmin;

        // Desde el portal, el solicitante siempre es el propio usuario.
        var requesterEmployeeId = request.RequesterEmployeeId;
        if (isEmployee)
        {
            requesterEmployeeId = await db.Employees
                .Where(e => e.UserId == currentUser.UserId)
                .Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync(ct);
        }

        var ticket = await tickets.CreateAsync(companyId, new CreateTicketRequest(
            Subject: request.Subject,
            Description: request.Description,
            Source: isEmployee ? TicketSource.Portal : request.Source,
            Priority: request.Priority,
            CategoryId: request.CategoryId,
            RequesterEmployeeId: requesterEmployeeId,
            RequesterName: isEmployee ? currentUser.FullName : request.RequesterName,
            RequesterEmail: isEmployee ? currentUser.Email : request.RequesterEmail,
            RequesterPhone: request.RequesterPhone,
            AssignedToUserId: isEmployee ? null : request.AssignedToUserId,
            AssetId: request.AssetId,
            Tags: request.Tags), ct);

        return TypedResults.Created($"/api/tickets/{ticket.Id}", new { ticket.Id, ticket.Number });
    }

    private static async Task<IResult> UpdateAsync(
        Guid id, UpdateTicketDto request, ITicketService tickets, CancellationToken ct)
    {
        await tickets.UpdateAsync(id, ticket =>
        {
            if (request.Subject is not null) ticket.Subject = request.Subject;
            if (request.Priority is { } priority) ticket.Priority = priority;
            if (request.CategoryId is { } categoryId) ticket.CategoryId = categoryId;
            if (request.AssetId is { } assetId) ticket.AssetId = assetId;
            if (request.Tags is not null) ticket.Tags = request.Tags;
        }, "Ticket actualizado", ct);

        return TypedResults.NoContent();
    }

    private static async Task<IResult> AddCommentAsync(
        Guid id, AddCommentDto request, HelpdeskDbContext db, ITicketService tickets,
        IEmailSender email, ICurrentUser currentUser, IOptions<AppOptions> appOptions, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Body))
            return TypedResults.Problem("El comentario no puede estar vacío.", statusCode: 400);

        var isEmployee = currentUser.CompanyRole == nameof(CompanyRole.Employee) && !currentUser.IsSuperAdmin;
        var comment = await tickets.AddCommentAsync(id, new AddCommentRequest(
            Body: request.Body,
            IsInternal: !isEmployee && request.IsInternal,
            Source: isEmployee ? TicketSource.Portal : TicketSource.Manual), ct);

        // Aviso por correo al solicitante cuando la respuesta es pública.
        if (!comment.IsInternal)
        {
            var ticket = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
            if (ticket?.RequesterEmail is { } to && !string.Equals(to, currentUser.Email, StringComparison.OrdinalIgnoreCase))
            {
                var link = $"{appOptions.Value.PublicWebUrl}/tickets/{ticket.Id}";
                await email.SendAsync(ticket.CompanyId, to,
                    $"[{ticket.Number}] {ticket.Subject}",
                    $"""
                     <p>Hay una nueva respuesta en su ticket <strong>{ticket.Number}</strong>:</p>
                     <blockquote>{System.Net.WebUtility.HtmlEncode(comment.Body)}</blockquote>
                     <p><a href="{link}">Ver el ticket</a></p>
                     """, ticket.ExternalRef, ct);
            }
        }

        return TypedResults.Ok(new { comment.Id });
    }

    private static async Task<IResult> ChangeStatusAsync(
        Guid id, ChangeStatusDto request, ITicketService tickets, CancellationToken ct)
    {
        var ticket = await tickets.ChangeStatusAsync(id, request.Status, request.Resolution, ct);
        return TypedResults.Ok(new { ticket.Id, status = ticket.Status.ToString() });
    }

    private static async Task<IResult> AssignAsync(Guid id, AssignTicketDto request, ITicketService tickets, CancellationToken ct)
    {
        var ticket = await tickets.AssignAsync(id, request.UserId, ct);
        return TypedResults.Ok(new { ticket.Id, ticket.AssignedToUserId });
    }

    private static async Task<IResult> UploadAttachmentAsync(
        Guid id, IFormFile file, HttpContext http, HelpdeskDbContext db,
        IFileStorage storage, IOptions<StorageOptions> storageOptions, CancellationToken ct)
    {
        var options = storageOptions.Value;
        if (file.Length == 0) return TypedResults.Problem("El archivo está vacío.", statusCode: 400);
        if (file.Length > options.MaxUploadBytes)
            return TypedResults.Problem($"El archivo supera el máximo de {options.MaxUploadBytes / (1024 * 1024)} MB.", statusCode: 400);

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!options.AllowedExtensions.Contains(extension))
            return TypedResults.Problem($"Tipo de archivo no permitido: {extension}", statusCode: 400);

        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null) return TypedResults.NotFound();

        await using var stream = file.OpenReadStream();
        var path = await storage.SaveAsync(stream, Path.Combine("tickets", ticket.CompanyId.ToString()), file.FileName, ct);

        var attachment = new Attachment
        {
            CompanyId = ticket.CompanyId,
            TicketId = ticket.Id,
            FileName = file.FileName,
            ContentType = file.ContentType,
            SizeBytes = file.Length,
            StoragePath = path,
            UploadedByUserId = http.User.UserId()
        };

        db.Attachments.Add(attachment);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new AttachmentDto(attachment.Id, attachment.FileName, attachment.ContentType, attachment.SizeBytes, attachment.CreatedAt));
    }

    private static async Task<IResult> DownloadAttachmentAsync(
        Guid attachmentId, HelpdeskDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var attachment = await db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == attachmentId, ct);
        if (attachment is null) return TypedResults.NotFound();

        var stream = await storage.TryOpenReadAsync(attachment.StoragePath, ct);
        return stream is null
            ? TypedResults.NotFound()
            : TypedResults.File(stream, attachment.ContentType, attachment.FileName);
    }

    private static async Task<IResult> ListCategoriesAsync(HelpdeskDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.TicketCategories.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder)
            .Select(c => new TicketCategoryDto(
                c.Id, c.Name, c.Description, c.Color, c.DefaultPriority,
                c.DefaultAssigneeUserId, c.SlaPolicyId, c.SortOrder, c.IsActive))
            .ToListAsync(ct));

    private static async Task<IResult> CreateCategoryAsync(
        UpsertTicketCategoryRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        var category = new TicketCategory
        {
            Name = request.Name.Trim(),
            Description = request.Description,
            Color = request.Color,
            DefaultPriority = request.DefaultPriority,
            DefaultAssigneeUserId = request.DefaultAssigneeUserId,
            SlaPolicyId = request.SlaPolicyId,
            SortOrder = request.SortOrder,
            IsActive = request.IsActive
        };

        db.TicketCategories.Add(category);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/ticket-categories/{category.Id}", new { category.Id });
    }

    private static async Task<IResult> UpdateCategoryAsync(
        Guid id, UpsertTicketCategoryRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        var category = await db.TicketCategories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null) return TypedResults.NotFound();

        category.Name = request.Name.Trim();
        category.Description = request.Description;
        category.Color = request.Color;
        category.DefaultPriority = request.DefaultPriority;
        category.DefaultAssigneeUserId = request.DefaultAssigneeUserId;
        category.SlaPolicyId = request.SlaPolicyId;
        category.SortOrder = request.SortOrder;
        category.IsActive = request.IsActive;

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ListSlaAsync(HelpdeskDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.SlaPolicies.AsNoTracking()
            .OrderByDescending(p => p.Priority)
            .Select(p => new SlaPolicyDto(
                p.Id, p.Name, p.Priority, p.FirstResponseMinutes, p.ResolutionMinutes,
                p.BusinessHoursOnly, p.BusinessStart, p.BusinessEnd, p.BusinessDays, p.IsActive, p.IsDefault))
            .ToListAsync(ct));

    private static async Task<IResult> CreateSlaAsync(UpsertSlaPolicyRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        var policy = new SlaPolicy();
        ApplySla(policy, request);
        db.SlaPolicies.Add(policy);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/sla-policies/{policy.Id}", new { policy.Id });
    }

    private static async Task<IResult> UpdateSlaAsync(
        Guid id, UpsertSlaPolicyRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        var policy = await db.SlaPolicies.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (policy is null) return TypedResults.NotFound();

        ApplySla(policy, request);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static void ApplySla(SlaPolicy policy, UpsertSlaPolicyRequest request)
    {
        policy.Name = request.Name.Trim();
        policy.Priority = request.Priority;
        policy.FirstResponseMinutes = request.FirstResponseMinutes;
        policy.ResolutionMinutes = request.ResolutionMinutes;
        policy.BusinessHoursOnly = request.BusinessHoursOnly;
        policy.BusinessStart = request.BusinessStart ?? new TimeOnly(8, 30);
        policy.BusinessEnd = request.BusinessEnd ?? new TimeOnly(17, 30);
        policy.BusinessDays = request.BusinessDays;
        policy.IsActive = request.IsActive;
        policy.IsDefault = request.IsDefault;
    }
}
