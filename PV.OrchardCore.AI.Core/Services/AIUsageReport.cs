using System.Globalization;
using System.Text;
using PV.OrchardCore.AI.Core.Models;
using PV.OrchardCore.AI.Core.ViewModels;

namespace PV.OrchardCore.AI.Core.Services;

/// <summary>Texty, které přehled spotřeby vkládá do dat grafu.</summary>
/// <param name="Other">Název řady se zbylými položkami.</param>
/// <param name="Input">Vstupní tokeny.</param>
/// <param name="Output">Výstupní tokeny.</param>
public sealed record UsageReportLabels(string Other, string Input, string Output);

/// <summary>
/// Sestaví přehled spotřeby a export z denních součtů. Čisté výpočty bez přístupu k databázi.
/// </summary>
public static class AIUsageReport
{
    // Delší období se vypisuje po měsících.
    private const int MaxDaysByDay = 92;

    // Kolik barev má paleta grafu; další položky se sloučí do „Ostatní“.
    private const int MaxSeries = 7;

    private const int MaxBars = 8;

    /// <summary>Sestaví přehled.</summary>
    /// <param name="allRows">Všechny řádky období, ještě nefiltrované (určují nabídky filtru a barvy).</param>
    /// <param name="filter">Filtr.</param>
    /// <param name="from">První den.</param>
    /// <param name="to">Poslední den.</param>
    /// <param name="moduleName">Převod ID modulu na název.</param>
    /// <param name="connectionName">Převod technického názvu připojení na zobrazovaný.</param>
    /// <param name="labels">Lokalizované texty.</param>
    /// <returns>Data stránky.</returns>
    public static UsageIndexViewModel Build(
        IReadOnlyList<AIUsageDaily> allRows,
        UsageFilter filter,
        DateOnly from,
        DateOnly to,
        Func<string, string> moduleName,
        Func<string, string> connectionName,
        UsageReportLabels labels)
    {
        var rows = allRows.Where(filter.Matches).ToList();
        var byMonth = to.DayNumber - from.DayNumber >= MaxDaysByDay;

        return new UsageIndexViewModel
        {
            Filter = filter,
            From = from,
            To = to,
            ByMonth = byMonth,
            ModuleOptions = Options(allRows.Select(r => r.ModuleId), filter.Module, moduleName),
            ModelOptions = Options(allRows.Select(r => r.ModelName), filter.Model, name => name),
            ConnectionOptions = Options(allRows.Select(r => r.ConnectionName), filter.Connection, connectionName),
            Totals = UsageTotals.Sum(rows),
            Modules = BuildModules(rows, moduleName, connectionName),
            Periods = rows
                .GroupBy(r => PeriodKey(r, byMonth), StringComparer.Ordinal)
                .OrderByDescending(g => g.Key, StringComparer.Ordinal)
                .Select(g => new PeriodUsageViewModel(FormatPeriod(g.Key, byMonth), UsageTotals.Sum(g)))
                .ToList(),
            Chart = BuildChart(allRows, rows, filter.SplitBy, from, to, byMonth, moduleName, labels),
            ModuleBars = BuildBars(rows, r => r.ModuleId, moduleName, labels.Other),
            ModelBars = BuildBars(rows, r => r.ModelName, name => name, labels.Other),
        };
    }

    /// <summary>Vytvoří CSV s denními součty vyhovujícími filtru.</summary>
    /// <param name="allRows">Řádky období.</param>
    /// <param name="filter">Filtr.</param>
    /// <param name="moduleName">Převod ID modulu na název.</param>
    /// <param name="connectionName">Převod technického názvu připojení na zobrazovaný.</param>
    /// <param name="header">Lokalizovaná záhlaví sloupců (12).</param>
    /// <param name="typeName">Lokalizovaný název druhu modelu.</param>
    /// <param name="processingName">Lokalizovaný název zpracování (<c>true</c> = dávka).</param>
    /// <param name="separator">Oddělovač, který čeká tabulkový procesor v jazyce správce.</param>
    /// <returns>Obsah souboru v UTF-8 s BOM, aby Excel poznal kódování.</returns>
    public static byte[] BuildCsv(
        IReadOnlyList<AIUsageDaily> allRows,
        UsageFilter filter,
        Func<string, string> moduleName,
        Func<string, string> connectionName,
        IReadOnlyList<string> header,
        Func<AIModelType, string> typeName,
        Func<bool, string> processingName,
        string separator)
    {
        var csv = new StringBuilder();
        AppendLine(header);

        var groups = allRows
            .Where(filter.Matches)
            .GroupBy(r => (r.Day, r.ModuleId, r.ConnectionName, r.ModelName, r.ModelType, r.IsBatch))
            .OrderBy(g => g.Key.Day, StringComparer.Ordinal)
            .ThenBy(g => g.Key.ModuleId, StringComparer.Ordinal)
            .ThenBy(g => g.Key.ModelName, StringComparer.Ordinal);

        foreach (var group in groups)
        {
            var totals = UsageTotals.Sum(group);

            AppendLine(
            [
                group.Key.Day,
                moduleName(group.Key.ModuleId),
                group.Key.ModuleId,
                connectionName(group.Key.ConnectionName),
                group.Key.ModelName,
                typeName(group.Key.ModelType),
                processingName(group.Key.IsBatch),
                Number(totals.Requests),
                Number(totals.RequestsWithoutUsage),
                Number(totals.InputTokens),
                Number(totals.OutputTokens),
                Number(totals.TotalTokens),
            ]);
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];

        void AppendLine(IEnumerable<string> values) => csv.AppendJoin(separator, values.Select(v => Escape(v, separator))).Append("\r\n");

        static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    }

    private static List<UsageOption> Options(IEnumerable<string> values, string? selected, Func<string, string> name)
        // Zvolená hodnota zůstává v nabídce, i když v novém období žádnou spotřebu nemá.
        => values.Concat(string.IsNullOrEmpty(selected) ? [] : [selected])
            .Distinct(StringComparer.Ordinal)
            .Select(v => new UsageOption(v, name(v)))
            .OrderBy(o => o.Text, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static List<ModuleUsageViewModel> BuildModules(List<AIUsageDaily> rows, Func<string, string> moduleName, Func<string, string> connectionName)
        => rows
            .GroupBy(r => r.ModuleId, StringComparer.Ordinal)
            .Select(module => new ModuleUsageViewModel(
                module.Key,
                moduleName(module.Key),
                UsageTotals.Sum(module),
                module
                    .GroupBy(r => (r.ConnectionName, r.ModelName, r.ModelType, r.IsBatch))
                    .Select(m => new ModelUsageViewModel(
                        m.Key.ModelName,
                        connectionName(m.Key.ConnectionName),
                        m.Key.ModelType,
                        m.Key.IsBatch,
                        UsageTotals.Sum(m)))
                    .OrderByDescending(m => m.Totals.TotalTokens)
                    .ThenByDescending(m => m.Totals.Requests)
                    .ToList()))
            .OrderByDescending(m => m.Totals.TotalTokens)
            .ThenByDescending(m => m.Totals.Requests)
            .ToList();

    private static UsageChart BuildChart(
        IReadOnlyList<AIUsageDaily> allRows,
        List<AIUsageDaily> rows,
        UsageSplit split,
        DateOnly from,
        DateOnly to,
        bool byMonth,
        Func<string, string> moduleName,
        UsageReportLabels labels)
    {
        // I období bez spotřeby mají v grafu své místo.
        var periods = new List<string>();
        for (var day = from; ; day = day.AddDays(1))
        {
            var key = day.ToString(byMonth ? "yyyy-MM" : "yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (periods.Count == 0 || periods[^1] != key)
            {
                periods.Add(key);
            }

            if (day >= to)
            {
                break;
            }
        }

        var index = periods.Select((key, i) => (key, i)).ToDictionary(p => p.key, p => p.i, StringComparer.Ordinal);

        long[] Values(IEnumerable<AIUsageDaily> source, Func<AIUsageDaily, long> value)
        {
            var values = new long[periods.Count];
            foreach (var row in source)
            {
                values[index[PeriodKey(row, byMonth)]] += value(row);
            }

            return values;
        }

        if (split == UsageSplit.Direction)
        {
            return new UsageChart(periods,
            [
                new UsageSeries(labels.Input, 1, Values(rows, r => r.InputTokens)),
                new UsageSeries(labels.Output, 2, Values(rows, r => r.OutputTokens)),
            ]);
        }

        Func<AIUsageDaily, string> keyOf = split == UsageSplit.Model ? r => r.ModelName : r => r.ModuleId;
        Func<string, string> nameOf = split == UsageSplit.Model ? name => name : moduleName;

        var slots = AssignSlots(allRows, rows, keyOf);
        var groups = rows.Where(r => r.InputTokens + r.OutputTokens > 0).ToLookup(r => slots.GetValueOrDefault(keyOf(r)));

        var series = groups
            .Where(g => g.Key > 0)
            .OrderBy(g => g.Key)
            .Select(g => new UsageSeries(nameOf(keyOf(g.First())), g.Key, Values(g, Total)))
            .ToList();

        if (groups.Contains(0))
        {
            series.Add(new UsageSeries(labels.Other, 0, Values(groups[0], Total)));
        }

        return new UsageChart(periods, series);
    }

    /// <summary>
    /// Přidělí barvy podle pořadí v celém období, aby je filtr neměnil. Položky mimo paletu dostanou barvu,
    /// jen když po filtrování nějaká zbyla.
    /// </summary>
    private static Dictionary<string, int> AssignSlots(IReadOnlyList<AIUsageDaily> allRows, List<AIUsageDaily> rows, Func<AIUsageDaily, string> keyOf)
    {
        var visible = rows.Where(r => Total(r) > 0).Select(keyOf).ToHashSet(StringComparer.Ordinal);
        var ranked = allRows
            .GroupBy(keyOf, StringComparer.Ordinal)
            .OrderByDescending(g => g.Sum(Total))
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key)
            .ToList();

        var slots = ranked.Take(MaxSeries)
            .Select((key, i) => (key, slot: i + 1))
            .Where(p => visible.Contains(p.key))
            .ToDictionary(p => p.key, p => p.slot, StringComparer.Ordinal);

        var free = new Queue<int>(Enumerable.Range(1, MaxSeries).Except(slots.Values));
        foreach (var key in ranked.Skip(MaxSeries).Where(visible.Contains))
        {
            if (!free.TryDequeue(out var slot))
            {
                break;
            }

            slots[key] = slot;
        }

        return slots;
    }

    private static List<UsageBar> BuildBars(List<AIUsageDaily> rows, Func<AIUsageDaily, string> keyOf, Func<string, string> nameOf, string other)
    {
        var items = rows
            .GroupBy(keyOf, StringComparer.Ordinal)
            .Select(g => (Name: nameOf(g.Key), Tokens: g.Sum(Total)))
            .Where(i => i.Tokens > 0)
            .OrderByDescending(i => i.Tokens)
            .ToList();

        if (items.Count > MaxBars)
        {
            var rest = items.Skip(MaxBars - 1).Sum(i => i.Tokens);
            items = [.. items.Take(MaxBars - 1), (other, rest)];
        }

        var max = items.Count == 0 ? 1 : items.Max(i => i.Tokens);

        return items.Select(i => new UsageBar(i.Name, i.Tokens, 100d * i.Tokens / max)).ToList();
    }

    private static long Total(AIUsageDaily row) => row.InputTokens + row.OutputTokens;

    private static string PeriodKey(AIUsageDaily row, bool byMonth) => byMonth ? row.Day[..7] : row.Day;

    private static string FormatPeriod(string key, bool byMonth) => byMonth
        ? DateOnly.ParseExact(key + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("Y", CultureInfo.CurrentCulture)
        : DateOnly.ParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d", CultureInfo.CurrentCulture);

    /// <summary>Uzavře hodnotu do uvozovek, když je to potřeba, a zabrání tabulkovému procesoru vyhodnotit ji jako vzorec.</summary>
    private static string Escape(string value, string separator)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0]))
        {
            value = "'" + value;
        }

        return value.Contains(separator, StringComparison.Ordinal) || value.AsSpan().IndexOfAny("\"\r\n") >= 0
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;
    }
}
