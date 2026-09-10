using Helpdesk.Domain.Entities;

namespace Helpdesk.Infrastructure.Services;

/// <summary>Calcula los vencimientos de SLA respetando, si la política lo pide, el horario laboral de la empresa.</summary>
public interface ISlaCalculator
{
    /// <param name="timeZoneId">Zona IANA de la empresa; el horario laboral se interpreta en esa hora local.</param>
    DateTimeOffset AddWorkingMinutes(SlaPolicy policy, DateTimeOffset from, int minutes, string timeZoneId);
}

public class SlaCalculator : ISlaCalculator
{
    public DateTimeOffset AddWorkingMinutes(SlaPolicy policy, DateTimeOffset from, int minutes, string timeZoneId)
    {
        if (!policy.BusinessHoursOnly) return from.AddMinutes(minutes);

        var workingDays = policy.BusinessDays
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(day => int.TryParse(day, out var value) ? (DayOfWeek)value : (DayOfWeek?)null)
            .Where(day => day is not null)
            .Select(day => day!.Value)
            .ToHashSet();

        if (workingDays.Count == 0 || policy.BusinessEnd <= policy.BusinessStart)
            return from.AddMinutes(minutes);

        var zone = ResolveZone(timeZoneId);
        var cursor = TimeZoneInfo.ConvertTime(from, zone);
        var remaining = TimeSpan.FromMinutes(minutes);

        // Avanza jornada a jornada consumiendo el saldo pendiente. El tope de 400 iteraciones
        // cubre incluso un SLA de varios meses sin arriesgar un bucle infinito.
        for (var guard = 0; remaining > TimeSpan.Zero && guard < 400; guard++)
        {
            var dayStart = AtLocalTime(cursor, policy.BusinessStart, zone);
            var dayEnd = AtLocalTime(cursor, policy.BusinessEnd, zone);

            if (!workingDays.Contains(cursor.DateTime.DayOfWeek) || cursor >= dayEnd)
            {
                cursor = NextDayStart(cursor, policy, zone);
                continue;
            }

            if (cursor < dayStart) cursor = dayStart;

            var available = dayEnd - cursor;
            if (available >= remaining) return cursor + remaining;

            remaining -= available;
            cursor = NextDayStart(cursor, policy, zone);
        }

        return cursor;
    }

    private static DateTimeOffset NextDayStart(DateTimeOffset cursor, SlaPolicy policy, TimeZoneInfo zone)
    {
        var nextDay = cursor.DateTime.Date.AddDays(1);
        return ToOffset(nextDay.Add(policy.BusinessStart.ToTimeSpan()), zone);
    }

    private static DateTimeOffset AtLocalTime(DateTimeOffset cursor, TimeOnly time, TimeZoneInfo zone) =>
        ToOffset(cursor.DateTime.Date.Add(time.ToTimeSpan()), zone);

    /// <summary>Convierte una hora local a un instante absoluto usando el desfase vigente ese día.</summary>
    private static DateTimeOffset ToOffset(DateTime localTime, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, zone.GetUtcOffset(unspecified));
    }

    /// <summary>Si la zona configurada no existe en el sistema, se cae a UTC en vez de romper el alta del ticket.</summary>
    private static TimeZoneInfo ResolveZone(string timeZoneId)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }
}
