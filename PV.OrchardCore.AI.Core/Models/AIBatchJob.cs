using OrchardCore.Data.Documents;

namespace PV.OrchardCore.AI.Core.Models;

public enum AIBatchJobStatus
{
    /// <summary>Odesláno, poskytovatel zpracovává.</summary>
    InProgress = 0,

    /// <summary>Výsledky jsou hotové, čekají na handler modulu.</summary>
    ResultsReady = 1,

    /// <summary>Handler výsledky zpracoval.</summary>
    Processed = 2,

    /// <summary>Dávka selhala, vypršela, nebo handler opakovaně selhal.</summary>
    Failed = 3,

    /// <summary>Zrušeno bez výsledků.</summary>
    Cancelled = 4,
}

/// <summary>
/// Evidovaná dávka. Ukládají se jen metadata, výsledky se stahují od poskytovatele až pro handler.
/// </summary>
public sealed class AIBatchJob
{
    public string Id { get; set; } = string.Empty;

    /// <summary>ID modelu v katalogu.</summary>
    public string ModelId { get; set; } = string.Empty;

    public string ConnectionName { get; set; } = string.Empty;

    public string ModelName { get; set; } = string.Empty;

    /// <summary>ID dávky u poskytovatele.</summary>
    public string ProviderBatchId { get; set; } = string.Empty;

    /// <summary>Chatová, nebo embeddingová dávka.</summary>
    public AIModelType Type { get; set; } = AIModelType.Chat;

    /// <summary>
    /// ID požadavků v pořadí odeslání – jen u poskytovatelů, kteří výsledky párují podle pořadí.
    /// Po zpracování výsledků se maže, aby dokument nerostl.
    /// </summary>
    public List<string>? OrderedCustomIds { get; set; }

    public string HandlerName { get; set; } = string.Empty;

    public string? Reference { get; set; }

    public int RequestCount { get; set; }

    public int? SucceededCount { get; set; }

    public int? FailedCount { get; set; }

    public AIBatchJobStatus Status { get; set; }

    public string? Error { get; set; }

    public int HandlerAttempts { get; set; }

    public bool CancelRequested { get; set; }

    public DateTime CreatedUtc { get; set; }

    public DateTime? LastCheckedUtc { get; set; }

    public DateTime? CompletedUtc { get; set; }
}

/// <summary>
/// Dokument se seznamem dávek (jeden na tenant).
/// </summary>
public sealed class AIBatchJobsDocument : Document
{
    public List<AIBatchJob> Jobs { get; set; } = [];
}
