using System.Globalization;
using Dapper;
using OrchardCore.Data;
using OrchardCore.Modules;
using OrchardCore.Settings;
using PV.OrchardCore.AI.Core.Models;
using YesSql;

namespace PV.OrchardCore.AI.Core.Services;

/// <summary>
/// Úložiště denních součtů spotřeby.
/// </summary>
public interface IAIUsageStore
{
    /// <summary>Přičte spotřebu k dnešnímu dni.</summary>
    /// <param name="entries">Změřená volání.</param>
    Task AddAsync(IReadOnlyCollection<AIUsageEntry> entries);

    /// <summary>Vrátí denní součty za období.</summary>
    /// <param name="from">První den (včetně).</param>
    /// <param name="to">Poslední den (včetně).</param>
    /// <returns>Řádky tabulky; stejný klíč se může opakovat.</returns>
    Task<IReadOnlyList<AIUsageDaily>> GetAsync(DateOnly from, DateOnly to);

    /// <summary>Dnešní datum v časovém pásmu webu.</summary>
    Task<DateOnly> GetTodayAsync();
}

/// <summary>
/// Výchozí <see cref="IAIUsageStore"/> nad vlastní tabulkou. Součty zvyšuje přímo v SQL,
/// aby se souběžné zápisy nepřepsaly.
/// </summary>
/// <remarks>
/// Používá vlastní připojení mimo <c>ISession</c>. Zápis proto nevolejte uprostřed požadavku s otevřenou
/// transakcí (SQLite by čekal na zámek), ale přes <see cref="IAIUsageRecorder"/>.
/// </remarks>
public sealed class AIUsageStore(
    IDbConnectionAccessor connectionAccessor,
    IStore store,
    ISiteService siteService,
    IClock clock) : IAIUsageStore
{
    private static readonly string[] _keyColumns =
    [
        nameof(AIUsageDaily.Day),
        nameof(AIUsageDaily.ModuleId),
        nameof(AIUsageDaily.ConnectionName),
        nameof(AIUsageDaily.ModelName),
        nameof(AIUsageDaily.ModelType),
        nameof(AIUsageDaily.IsBatch),
    ];

    private static readonly string[] _valueColumns =
    [
        nameof(AIUsageDaily.Requests),
        nameof(AIUsageDaily.RequestsWithoutUsage),
        nameof(AIUsageDaily.InputTokens),
        nameof(AIUsageDaily.OutputTokens),
    ];

    private ISqlDialect Dialect => store.Configuration.SqlDialect;

    private string Table => Dialect.QuoteForTableName(store.Configuration.TablePrefix + AIUsageDaily.TableName, store.Configuration.Schema);

    /// <inheritdoc/>
    public async Task AddAsync(IReadOnlyCollection<AIUsageEntry> entries)
    {
        if (entries.Count == 0)
        {
            return;
        }

        var day = Format(await GetTodayAsync());

        // Seřazení drží u souběžných zápisů stejné pořadí zámků.
        var rows = entries
            .GroupBy(e => (e.ModuleId, e.ConnectionName, e.ModelName, e.ModelType, e.IsBatch))
            .OrderBy(g => g.Key)
            .Select(g => new
            {
                Day = day,
                ModuleId = Truncate(g.Key.ModuleId),
                ConnectionName = Truncate(g.Key.ConnectionName),
                ModelName = Truncate(g.Key.ModelName),
                ModelType = (int)g.Key.ModelType,
                g.Key.IsBatch,
                Requests = g.Sum(e => e.Requests),
                RequestsWithoutUsage = g.Sum(e => e.RequestsWithoutUsage),
                InputTokens = g.Sum(e => e.InputTokens),
                OutputTokens = g.Sum(e => e.OutputTokens),
            })
            .ToList();

        var set = string.Join(", ", _valueColumns.Select(c => $"{Quote(c)} = {Quote(c)} + @{c}"));
        var where = string.Join(" AND ", _keyColumns.Select(c => $"{Quote(c)} = @{c}"));
        var columns = _keyColumns.Concat(_valueColumns).ToList();

        var update = $"UPDATE {Table} SET {set} WHERE {where}";
        var insert = $"INSERT INTO {Table} ({string.Join(", ", columns.Select(Quote))}) VALUES ({string.Join(", ", columns.Select(c => "@" + c))})";

        await using var connection = connectionAccessor.CreateConnection();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync(store.Configuration.IsolationLevel);

        foreach (var row in rows)
        {
            // Dva souběžné první zápisy dne mohou vložit dva řádky. Nevadí, při čtení se sčítají.
            if (await connection.ExecuteAsync(update, row, transaction) == 0)
            {
                await connection.ExecuteAsync(insert, row, transaction);
            }
        }

        await transaction.CommitAsync();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AIUsageDaily>> GetAsync(DateOnly from, DateOnly to)
    {
        var columns = string.Join(", ", _keyColumns.Concat(_valueColumns).Select(Quote));
        var day = Quote(nameof(AIUsageDaily.Day));

        await using var connection = connectionAccessor.CreateConnection();
        await connection.OpenAsync();

        var rows = await connection.QueryAsync<AIUsageDaily>(
            $"SELECT {columns} FROM {Table} WHERE {day} >= @From AND {day} <= @To",
            new { From = Format(from), To = Format(to) });

        return rows.AsList();
    }

    /// <inheritdoc/>
    public async Task<DateOnly> GetTodayAsync()
    {
        var site = await siteService.GetSiteSettingsAsync();
        var now = clock.ConvertToTimeZone(new DateTimeOffset(clock.UtcNow, TimeSpan.Zero), clock.GetTimeZone(site.TimeZoneId));

        return DateOnly.FromDateTime(now.DateTime);
    }

    private string Quote(string column) => Dialect.QuoteForColumnName(column);

    private static string Format(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Truncate(string value) => value.Length > 255 ? value[..255] : value;
}
