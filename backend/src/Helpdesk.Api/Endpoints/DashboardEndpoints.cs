using Helpdesk.Api.Auth;
using Helpdesk.Api.Contracts;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

public static class DashboardEndpoints
{
    public static void MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/dashboard").WithTags("Tablero").RequireAuthorization(Policies.Technician);
        group.MapGet("/", GetSummaryAsync);
    }

    private static async Task<IResult> GetSummaryAsync(HelpdeskDbContext db, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var last30Days = now.AddDays(-30);

        var assetStats = await db.Assets.AsNoTracking()
            .GroupBy(a => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Available = g.Count(a => a.Status == AssetStatus.Available),
                Assigned = g.Count(a => a.Status == AssetStatus.Assigned),
                InService = g.Count(a => a.Status == AssetStatus.InService),
                InRepair = g.Count(a => a.Status == AssetStatus.InRepair),
                Retired = g.Count(a => a.Status == AssetStatus.Retired),
                TotalValue = g.Sum(a => a.PurchaseCost ?? 0)
            })
            .FirstOrDefaultAsync(ct);

        var ticketStats = await db.Tickets.AsNoTracking()
            .GroupBy(t => 1)
            .Select(g => new
            {
                Open = g.Count(t => t.Status == TicketStatus.Open),
                New = g.Count(t => t.Status == TicketStatus.New),
                Pending = g.Count(t => t.Status == TicketStatus.Pending || t.Status == TicketStatus.OnHold),
                Resolved30 = g.Count(t => t.ResolvedAt != null && t.ResolvedAt >= last30Days),
                Breached = g.Count(t => (t.FirstResponseBreached || t.ResolutionBreached) &&
                                        t.Status != TicketStatus.Closed && t.Status != TicketStatus.Cancelled)
            })
            .FirstOrDefaultAsync(ct);

        // Postgres no expone un DATEDIFF traducible por EF, así que se traen sólo las dos marcas de tiempo.
        var resolutionSpans = await db.Tickets.AsNoTracking()
            .Where(t => t.ResolvedAt != null && t.ResolvedAt >= last30Days)
            .Select(t => new { t.CreatedAt, ResolvedAt = t.ResolvedAt!.Value })
            .ToListAsync(ct);

        var avgResolutionHours = resolutionSpans.Count == 0
            ? 0
            : resolutionSpans.Average(t => (t.ResolvedAt - t.CreatedAt).TotalHours);

        // Los agrupados se proyectan a tipos anónimos y se convierten al DTO en memoria:
        // EF no traduce un constructor de record con constantes dentro del Select del GroupBy.
        var assetsByCategory = (await db.Assets.AsNoTracking()
                .GroupBy(a => a.Category.Name)
                .Select(g => new { Name = g.Key, Count = g.Count() })
                .ToListAsync(ct))
            .OrderByDescending(row => row.Count)
            .Select(row => new CategoryCount(row.Name, null, row.Count))
            .ToList();

        var ticketsByCategory = (await db.Tickets.AsNoTracking()
                .Where(t => t.Status != TicketStatus.Closed && t.Status != TicketStatus.Cancelled)
                .GroupBy(t => new
                {
                    Name = t.Category != null ? t.Category.Name : "Sin categoría",
                    Color = t.Category != null ? t.Category.Color : null,
                })
                .Select(g => new { g.Key.Name, g.Key.Color, Count = g.Count() })
                .ToListAsync(ct))
            .OrderByDescending(row => row.Count)
            .Select(row => new CategoryCount(row.Name, row.Color, row.Count))
            .ToList();

        var recentTickets = await db.Tickets.AsNoTracking()
            .OrderByDescending(t => t.CreatedAt)
            .Take(8)
            .Select(t => new TicketListItem(
                t.Id, t.Number, t.Subject, t.Status, t.Priority, t.Source,
                t.Category != null ? t.Category.Name : null,
                t.Category != null ? t.Category.Color : null,
                t.RequesterName,
                t.AssignedToUser != null ? t.AssignedToUser.FullName : null,
                t.Asset != null ? t.Asset.AssetTag : null,
                t.CreatedAt, t.ResolutionDueAt, t.FirstResponseBreached, t.ResolutionBreached))
            .ToListAsync(ct);

        var recentActas = await db.Actas.AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .Take(8)
            .Select(a => new ActaListItem(
                a.Id, a.Number, a.Type, a.Status, a.ActaDate, a.EmitterName, a.ReceiverName,
                a.Items.Count, a.SignedScanPath != null, a.IsLegacy, a.LocationName))
            .ToListAsync(ct);

        var overdue = (await db.AssetAssignments.AsNoTracking()
                .Where(a => a.Status == AssignmentStatus.Active && a.ExpectedReturnAt != null && a.ExpectedReturnAt < now)
                .OrderBy(a => a.ExpectedReturnAt)
                .Take(10)
                .Select(a => new
                {
                    a.Id,
                    a.Asset.AssetTag,
                    AssetName = a.Asset.Name,
                    CustodianName = a.Employee != null ? a.Employee.FullName : a.Location!.Name,
                    ExpectedReturnAt = a.ExpectedReturnAt!.Value
                })
                .ToListAsync(ct))
            .Select(a => new OverdueAssignment(
                a.Id, a.AssetTag, a.AssetName, a.CustodianName, a.ExpectedReturnAt,
                (int)(now - a.ExpectedReturnAt).TotalDays))
            .ToList();

        return TypedResults.Ok(new DashboardSummary(
            new AssetSummary(
                assetStats?.Total ?? 0, assetStats?.Available ?? 0, assetStats?.Assigned ?? 0,
                assetStats?.InService ?? 0, assetStats?.InRepair ?? 0, assetStats?.Retired ?? 0,
                assetStats?.TotalValue ?? 0),
            new TicketSummary(
                ticketStats?.Open ?? 0, ticketStats?.New ?? 0, ticketStats?.Pending ?? 0,
                ticketStats?.Resolved30 ?? 0, ticketStats?.Breached ?? 0, Math.Round(avgResolutionHours, 1)),
            assetsByCategory, ticketsByCategory, recentTickets, recentActas, overdue));
    }
}
