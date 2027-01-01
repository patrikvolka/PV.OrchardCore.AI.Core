using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.ViewModels;

/// <summary>
/// Součet spotřeby.
/// </summary>
/// <param name="Requests">Počet požadavků.</param>
/// <param name="RequestsWithoutUsage">Počet požadavků, u kterých poskytovatel spotřebu neuvedl.</param>
/// <param name="InputTokens">Vstupní tokeny.</param>
/// <param name="OutputTokens">Výstupní tokeny.</param>
public sealed record UsageTotals(long Requests, long RequestsWithoutUsage, long InputTokens, long OutputTokens)
{
    /// <summary>Vstupní a výstupní tokeny dohromady.</summary>
    public long TotalTokens => InputTokens + OutputTokens;

    /// <summary>Sečte řádky denních součtů.</summary>
    /// <param name="rows">Řádky.</param>
    /// <returns>Součet.</returns>
    public static UsageTotals Sum(IEnumerable<AIUsageDaily> rows)
        => rows.Aggregate(new UsageTotals(0, 0, 0, 0), (t, r) => new UsageTotals(
            t.Requests + r.Requests,
            t.RequestsWithoutUsage + r.RequestsWithoutUsage,
            t.InputTokens + r.InputTokens,
            t.OutputTokens + r.OutputTokens));
}

/// <summary>Spotřeba modulu s rozpisem podle modelů.</summary>
/// <param name="ModuleId">ID modulu.</param>
/// <param name="ModuleName">Název modulu z manifestu, nebo jeho ID.</param>
/// <param name="Totals">Součet modulu.</param>
/// <param name="Models">Rozpis podle modelů.</param>
public sealed record ModuleUsageViewModel(string ModuleId, string ModuleName, UsageTotals Totals, List<ModelUsageViewModel> Models);

/// <summary>Spotřeba jednoho modelu v modulu.</summary>
/// <param name="ModelName">ID modelu u poskytovatele.</param>
/// <param name="ConnectionDisplayName">Název připojení.</param>
/// <param name="ModelType">Druh modelu.</param>
/// <param name="IsBatch">Spotřeba z dávek.</param>
/// <param name="Totals">Součet.</param>
public sealed record ModelUsageViewModel(string ModelName, string ConnectionDisplayName, AIModelType ModelType, bool IsBatch, UsageTotals Totals);

/// <summary>Spotřeba za den nebo měsíc.</summary>
/// <param name="Label">Popisek období.</param>
/// <param name="Totals">Součet.</param>
public sealed record PeriodUsageViewModel(string Label, UsageTotals Totals);

/// <summary>
/// Stránka Spotřeba.
/// </summary>
public sealed class UsageIndexViewModel
{
    /// <summary>Nabízené délky období ve dnech.</summary>
    public static readonly int[] AllowedDays = [7, 30, 90, 365];

    /// <summary>Zvolená délka období ve dnech.</summary>
    public int Days { get; set; }

    /// <summary>První den období.</summary>
    public DateOnly From { get; set; }

    /// <summary>Poslední den období.</summary>
    public DateOnly To { get; set; }

    /// <summary>Průběh je po měsících (u dlouhého období), jinak po dnech.</summary>
    public bool ByMonth { get; set; }

    /// <summary>Součet za celé období.</summary>
    public UsageTotals Totals { get; set; } = new(0, 0, 0, 0);

    /// <summary>Spotřeba podle modulů, od nejvyšší.</summary>
    public List<ModuleUsageViewModel> Modules { get; set; } = [];

    /// <summary>Průběh v čase, od nejnovějšího.</summary>
    public List<PeriodUsageViewModel> Periods { get; set; } = [];
}
