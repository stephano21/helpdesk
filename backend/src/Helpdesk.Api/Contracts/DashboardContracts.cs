namespace Helpdesk.Api.Contracts;

public record DashboardSummary(
    AssetSummary Assets,
    TicketSummary Tickets,
    IReadOnlyList<CategoryCount> AssetsByCategory,
    IReadOnlyList<CategoryCount> TicketsByCategory,
    IReadOnlyList<TicketListItem> RecentTickets,
    IReadOnlyList<ActaListItem> RecentActas,
    IReadOnlyList<OverdueAssignment> OverdueAssignments);

public record AssetSummary(int Total, int Available, int Assigned, int InRepair, int Retired, decimal TotalValue);

public record TicketSummary(int Open, int New, int Pending, int ResolvedLast30Days, int Breached, double AvgResolutionHours);

public record CategoryCount(string Name, string? Color, int Count);

public record OverdueAssignment(
    Guid AssignmentId, string AssetTag, string AssetName, string EmployeeName,
    DateTimeOffset ExpectedReturnAt, int DaysOverdue);
