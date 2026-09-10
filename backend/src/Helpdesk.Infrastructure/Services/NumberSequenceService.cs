using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Infrastructure.Services;

/// <summary>Correlativos por empresa. El incremento se hace en un único UPSERT atómico para evitar huecos y duplicados.</summary>
public interface INumberSequenceService
{
    Task<int> NextAsync(Guid companyId, string scope, CancellationToken ct = default);

    /// <summary>Valor actual del correlativo sin consumirlo.</summary>
    Task<int> PeekAsync(Guid companyId, string scope, CancellationToken ct = default);

    /// <summary>Fija el correlativo; el siguiente documento saldrá con <paramref name="value"/> + 1.</summary>
    Task SetAsync(Guid companyId, string scope, int value, CancellationToken ct = default);

    /// <summary>
    /// Sube el correlativo hasta <paramref name="value"/> si venía por debajo. Se usa tras cargar
    /// un acta histórica con número propio, para que la numeración automática siga desde ahí.
    /// </summary>
    Task EnsureAtLeastAsync(Guid companyId, string scope, int value, CancellationToken ct = default);

    /// <summary>Discriminador del correlativo de actas para un tipo dado.</summary>
    static string ActaScope(ActaType type) => $"acta:{type}";
    Task<(string Number, int Sequence)> NextActaNumberAsync(Company company, ActaType type, CancellationToken ct = default);
    Task<(string Number, int Sequence)> NextTicketNumberAsync(Company company, CancellationToken ct = default);

    /// <summary>Etiqueta interna del equipo: IC-LAP-0001. La asigna el sistema, nunca se teclea.</summary>
    Task<string> NextAssetTagAsync(Company company, AssetCategory category, CancellationToken ct = default);

    /// <summary>Discriminador del correlativo de etiquetas de un tipo de equipo.</summary>
    static string AssetTagScope(string categoryCode) => $"asset:{categoryCode}";
}

public class NumberSequenceService(HelpdeskDbContext db) : INumberSequenceService
{
    public async Task<int> NextAsync(Guid companyId, string scope, CancellationToken ct = default)
    {
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;

        var values = await db.Database
            .SqlQueryRaw<int>(
                """
                INSERT INTO number_sequences ("Id", "CompanyId", "Scope", "LastValue", "CreatedAt")
                VALUES ({0}, {1}, {2}, 1, {3})
                ON CONFLICT ("CompanyId", "Scope")
                DO UPDATE SET "LastValue" = number_sequences."LastValue" + 1, "UpdatedAt" = {3}
                RETURNING "LastValue" AS "Value"
                """, id, companyId, scope, now)
            .ToListAsync(ct);

        return values[0];
    }

    public async Task<int> PeekAsync(Guid companyId, string scope, CancellationToken ct = default) =>
        await db.NumberSequences.IgnoreQueryFilters()
            .Where(s => s.CompanyId == companyId && s.Scope == scope)
            .Select(s => s.LastValue)
            .FirstOrDefaultAsync(ct);

    public async Task SetAsync(Guid companyId, string scope, int value, CancellationToken ct = default)
    {
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;

        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO number_sequences ("Id", "CompanyId", "Scope", "LastValue", "CreatedAt")
            VALUES ({0}, {1}, {2}, {3}, {4})
            ON CONFLICT ("CompanyId", "Scope")
            DO UPDATE SET "LastValue" = {3}, "UpdatedAt" = {4}
            """, [id, companyId, scope, value, now], ct);
    }

    public async Task EnsureAtLeastAsync(Guid companyId, string scope, int value, CancellationToken ct = default)
    {
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;

        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO number_sequences ("Id", "CompanyId", "Scope", "LastValue", "CreatedAt")
            VALUES ({0}, {1}, {2}, {3}, {4})
            ON CONFLICT ("CompanyId", "Scope")
            DO UPDATE SET "LastValue" = GREATEST(number_sequences."LastValue", {3}), "UpdatedAt" = {4}
            """, [id, companyId, scope, value, now], ct);
    }

    /// <summary>Genera ACT-IC-000-001 / DEV-IC-000-001 según el tipo y los prefijos de la empresa.</summary>
    public async Task<(string Number, int Sequence)> NextActaNumberAsync(Company company, ActaType type, CancellationToken ct = default)
    {
        var scope = $"acta:{type}";
        var seq = await NextAsync(company.Id, scope, ct);
        var prefix = type == ActaType.Delivery ? company.ActaDeliveryPrefix : company.ActaReturnPrefix;
        return ($"{prefix}-{FormatSixDigits(seq)}", seq);
    }

    /// <summary>Genera TK-IC-2026-0001, con correlativo que reinicia cada año.</summary>
    public async Task<(string Number, int Sequence)> NextTicketNumberAsync(Company company, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var seq = await NextAsync(company.Id, $"ticket:{year}", ct);
        return ($"{company.TicketPrefix}-{year}-{seq:0000}", seq);
    }

    /// <summary>
    /// Etiqueta del equipo, con el correlativo por empresa y tipo. La primera vez que se usa un
    /// prefijo el contador se siembra con la etiqueta más alta que ya exista, para no repetir las
    /// que se cargaron antes de que esto fuera automático. Si aun así el número cayera sobre una
    /// etiqueta ocupada —hay huecos en las series heredadas— se sigue avanzando hasta una libre.
    /// </summary>
    public async Task<string> NextAssetTagAsync(Company company, AssetCategory category, CancellationToken ct = default)
    {
        var prefix = $"{company.Code}-{category.Code}-";
        var scope = INumberSequenceService.AssetTagScope(category.Code);

        var usadas = await db.Assets.IgnoreQueryFilters()
            .Where(a => a.CompanyId == company.Id && a.AssetTag.StartsWith(prefix))
            .Select(a => a.AssetTag)
            .ToListAsync(ct);

        if (await PeekAsync(company.Id, scope, ct) == 0 && usadas.Count > 0)
        {
            var mayor = usadas
                .Select(tag => int.TryParse(tag[prefix.Length..], out var n) ? n : 0)
                .DefaultIfEmpty(0)
                .Max();
            await EnsureAtLeastAsync(company.Id, scope, mayor, ct);
        }

        var ocupadas = usadas.ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var intento = 0; intento < 1000; intento++)
        {
            var tag = $"{prefix}{await NextAsync(company.Id, scope, ct):0000}";
            if (!ocupadas.Contains(tag)) return tag;
        }

        throw new InvalidOperationException(
            $"No se encontró una etiqueta libre para el prefijo {prefix}.");
    }

    /// <summary>1 -> "000-001", tal como aparece en las actas actuales.</summary>
    public static string FormatSixDigits(int value)
    {
        var padded = value.ToString("000000");
        return $"{padded[..3]}-{padded[3..]}";
    }

    /// <summary>Arma el número completo de un acta a partir de un correlativo dado.</summary>
    public static string BuildActaNumber(Company company, ActaType type, int sequence)
    {
        var prefix = type == ActaType.Delivery ? company.ActaDeliveryPrefix : company.ActaReturnPrefix;
        return $"{prefix}-{FormatSixDigits(sequence)}";
    }
}
