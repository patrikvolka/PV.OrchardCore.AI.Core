namespace PV.OrchardCore.AI.Core.Models;

/// <summary>
/// Spotřeba jednoho volání modelu nebo jedné dávky, jak ji změřil AI.Core.
/// </summary>
/// <param name="ModuleId">ID modulu, který model použil.</param>
/// <param name="ConnectionName">Technický název připojení.</param>
/// <param name="ModelName">ID modelu u poskytovatele.</param>
/// <param name="ModelType">Druh modelu.</param>
/// <param name="IsBatch">Spotřeba pochází z dávky (Batch API).</param>
/// <param name="Requests">Počet požadavků.</param>
/// <param name="RequestsWithoutUsage">Počet požadavků, u kterých poskytovatel spotřebu neuvedl.</param>
/// <param name="InputTokens">Vstupní tokeny včetně tokenů z cache.</param>
/// <param name="OutputTokens">Výstupní tokeny včetně uvažování modelu.</param>
public sealed record AIUsageEntry(
    string ModuleId,
    string ConnectionName,
    string ModelName,
    AIModelType ModelType,
    bool IsBatch,
    long Requests,
    long RequestsWithoutUsage,
    long InputTokens,
    long OutputTokens);

/// <summary>
/// Denní součet spotřeby jednoho modulu a modelu (řádek tabulky <see cref="TableName"/>).
/// </summary>
/// <remarks>Pro stejný den a klíč může existovat víc řádků (souběžný první zápis), při čtení se proto vždy sčítají.</remarks>
public sealed class AIUsageDaily
{
    /// <summary>Název tabulky bez předpony tenanta.</summary>
    public const string TableName = "PV_AIUsageDaily";

    /// <summary>Den v časovém pásmu webu ve tvaru <c>yyyy-MM-dd</c>.</summary>
    public string Day { get; set; } = string.Empty;

    /// <summary>ID modulu, který model použil.</summary>
    public string ModuleId { get; set; } = string.Empty;

    /// <summary>Technický název připojení.</summary>
    public string ConnectionName { get; set; } = string.Empty;

    /// <summary>ID modelu u poskytovatele.</summary>
    public string ModelName { get; set; } = string.Empty;

    /// <summary>Druh modelu.</summary>
    public AIModelType ModelType { get; set; }

    /// <summary>Spotřeba pochází z dávek (Batch API).</summary>
    public bool IsBatch { get; set; }

    /// <summary>Počet požadavků.</summary>
    public long Requests { get; set; }

    /// <summary>Počet požadavků, u kterých poskytovatel spotřebu neuvedl.</summary>
    public long RequestsWithoutUsage { get; set; }

    /// <summary>Vstupní tokeny včetně tokenů z cache.</summary>
    public long InputTokens { get; set; }

    /// <summary>Výstupní tokeny včetně uvažování modelu.</summary>
    public long OutputTokens { get; set; }
}
