using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.ViewModels;

/// <summary>Způsob zpracování, podle kterého lze spotřebu filtrovat.</summary>
public enum UsageProcessing
{
    /// <summary>Běžná volání s okamžitou odpovědí.</summary>
    Realtime,

    /// <summary>Dávky (Batch API).</summary>
    Batch,
}

/// <summary>Podle čeho se dělí sloupce grafu v čase.</summary>
public enum UsageSplit
{
    /// <summary>Podle modulu.</summary>
    Module,

    /// <summary>Podle modelu.</summary>
    Model,

    /// <summary>Na vstupní a výstupní tokeny.</summary>
    Direction,
}

/// <summary>
/// Filtr stránky Spotřeba. Hodnoty přicházejí z adresy, prázdná hodnota znamená „vše“.
/// </summary>
public sealed class UsageFilter
{
    /// <summary>Výchozí délka období ve dnech.</summary>
    public const int DefaultDays = 30;

    /// <summary>Hodnota <see cref="Days"/> pro vlastní období.</summary>
    public const int CustomDays = 0;

    /// <summary>Nabízené délky období ve dnech.</summary>
    public static readonly int[] AllowedDays = [7, 30, 90, 365];

    // Ochrana před nesmyslně dlouhým obdobím zadaným v adrese.
    private const int MaxDays = 3660;

    /// <summary>Délka období ve dnech, nebo <see cref="CustomDays"/>.</summary>
    public int Days { get; set; } = DefaultDays;

    /// <summary>První den vlastního období.</summary>
    public DateOnly? From { get; set; }

    /// <summary>Poslední den vlastního období.</summary>
    public DateOnly? To { get; set; }

    /// <summary>ID modulu.</summary>
    public string? Module { get; set; }

    /// <summary>ID modelu u poskytovatele.</summary>
    public string? Model { get; set; }

    /// <summary>Technický název připojení.</summary>
    public string? Connection { get; set; }

    /// <summary>Druh modelu.</summary>
    public AIModelType? Type { get; set; }

    /// <summary>Způsob zpracování.</summary>
    public UsageProcessing? Processing { get; set; }

    /// <summary>Dělení grafu. Na výběr řádků nemá vliv.</summary>
    public UsageSplit SplitBy { get; set; }

    /// <summary>Doplní období: nepovolené hodnoty nahradí výchozími a prohozená data srovná.</summary>
    /// <param name="today">Dnešní datum v pásmu webu.</param>
    /// <returns>První a poslední den období.</returns>
    public (DateOnly From, DateOnly To) ResolvePeriod(DateOnly today)
    {
        if (Days != CustomDays)
        {
            if (!AllowedDays.Contains(Days))
            {
                Days = DefaultDays;
            }

            return (today.AddDays(1 - Days), today);
        }

        var to = To ?? today;
        var from = From ?? (to.DayNumber >= DefaultDays ? to.AddDays(1 - DefaultDays) : DateOnly.MinValue);

        if (from > to)
        {
            (from, to) = (to, from);
        }

        if (to.DayNumber - from.DayNumber >= MaxDays)
        {
            from = to.AddDays(1 - MaxDays);
        }

        return (from, to);
    }

    /// <summary>Zjistí, zda řádek filtru odpovídá.</summary>
    /// <param name="row">Denní součet.</param>
    /// <returns><c>true</c>, když se má započítat.</returns>
    public bool Matches(AIUsageDaily row)
        => (string.IsNullOrEmpty(Module) || row.ModuleId == Module)
            && (string.IsNullOrEmpty(Model) || row.ModelName == Model)
            && (string.IsNullOrEmpty(Connection) || row.ConnectionName == Connection)
            && (Type is null || row.ModelType == Type)
            && (Processing is null || row.IsBatch == (Processing == UsageProcessing.Batch));
}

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

/// <summary>Položka nabídky filtru.</summary>
/// <param name="Value">Hodnota v adrese.</param>
/// <param name="Text">Zobrazený název.</param>
public sealed record UsageOption(string Value, string Text);

/// <summary>Jeden pruh srovnávacího grafu.</summary>
/// <param name="Name">Název modulu nebo modelu.</param>
/// <param name="Tokens">Tokeny celkem.</param>
/// <param name="Percent">Délka pruhu v procentech nejdelšího.</param>
public sealed record UsageBar(string Name, long Tokens, double Percent);

/// <summary>Řada grafu v čase.</summary>
/// <param name="Name">Název řady.</param>
/// <param name="Slot">Číslo barvy 1–7, 0 = ostatní (šedá).</param>
/// <param name="Values">Tokeny po obdobích, ve stejném pořadí jako <see cref="UsageChart.Periods"/>.</param>
public sealed record UsageSeries(string Name, int Slot, long[] Values);

/// <summary>Data grafu v čase, předávají se skriptu jako JSON.</summary>
/// <param name="Periods">Období od nejstaršího (<c>yyyy-MM-dd</c>, nebo <c>yyyy-MM</c>).</param>
/// <param name="Series">Řady.</param>
public sealed record UsageChart(List<string> Periods, List<UsageSeries> Series);

/// <summary>
/// Stránka Spotřeba.
/// </summary>
public sealed class UsageIndexViewModel
{
    /// <summary>Použitý filtr.</summary>
    public UsageFilter Filter { get; set; } = new();

    /// <summary>První den období.</summary>
    public DateOnly From { get; set; }

    /// <summary>Poslední den období.</summary>
    public DateOnly To { get; set; }

    /// <summary>Průběh je po měsících (u dlouhého období), jinak po dnech.</summary>
    public bool ByMonth { get; set; }

    /// <summary>Moduly nabízené ve filtru.</summary>
    public List<UsageOption> ModuleOptions { get; set; } = [];

    /// <summary>Modely nabízené ve filtru.</summary>
    public List<UsageOption> ModelOptions { get; set; } = [];

    /// <summary>Připojení nabízená ve filtru.</summary>
    public List<UsageOption> ConnectionOptions { get; set; } = [];

    /// <summary>Součet za celé období.</summary>
    public UsageTotals Totals { get; set; } = new(0, 0, 0, 0);

    /// <summary>Spotřeba podle modulů, od nejvyšší.</summary>
    public List<ModuleUsageViewModel> Modules { get; set; } = [];

    /// <summary>Průběh v čase, od nejnovějšího.</summary>
    public List<PeriodUsageViewModel> Periods { get; set; } = [];

    /// <summary>Graf v čase.</summary>
    public UsageChart Chart { get; set; } = new([], []);

    /// <summary>Srovnání modulů.</summary>
    public List<UsageBar> ModuleBars { get; set; } = [];

    /// <summary>Srovnání modelů.</summary>
    public List<UsageBar> ModelBars { get; set; } = [];
}
