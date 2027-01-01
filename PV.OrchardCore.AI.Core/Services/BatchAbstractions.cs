using Microsoft.Extensions.AI;
using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.Services;

/// <summary>
/// Jeden požadavek v dávce. Podporuje textové zprávy (system / user / assistant).
/// </summary>
public sealed class AIBatchRequest
{
    /// <summary>ID požadavku, podle kterého modul spáruje výsledek. Povolené znaky: písmena, číslice, '-' a '_' (max. 64).</summary>
    public required string CustomId { get; init; }

    public required IList<ChatMessage> Messages { get; init; }

    /// <summary>Volitelně <see cref="ChatOptions.MaxOutputTokens"/> a <see cref="ChatOptions.Instructions"/> (systémový prompt).</summary>
    public ChatOptions? Options { get; init; }
}

/// <summary>
/// Jeden dokument (text) v embeddingové dávce.
/// </summary>
public sealed class AIEmbeddingBatchRequest
{
    /// <summary>ID dokumentu, podle kterého modul spáruje vektor. Povolené znaky: písmena, číslice, '-' a '_' (max. 64).</summary>
    public required string CustomId { get; init; }

    public required string Text { get; init; }
}

/// <summary>
/// Výsledek jednoho požadavku dávky. U chatové dávky je vyplněný <see cref="Text"/>, u embeddingové <see cref="Embedding"/>.
/// </summary>
public sealed record AIBatchResult(string CustomId, bool Succeeded, string? Text, string? Error, float[]? Embedding = null)
{
    /// <summary>Spotřeba požadavku, pokud ji poskytovatel uvedl.</summary>
    public UsageDetails? Usage { get; init; }
}

/// <summary>
/// Výsledek odeslání dávky poskytovateli.
/// </summary>
/// <param name="OrderedCustomIds">
/// Jen pro poskytovatele, kteří ve výsledcích nevracejí ID požadavků (párují se podle pořadí).
/// AI.Core seznam uloží k dávce a předá ho zpět v <see cref="AIBatchHandle"/>.
/// </param>
public sealed record AIBatchSubmission(string ProviderBatchId, IReadOnlyList<string>? OrderedCustomIds = null);

/// <summary>
/// Odkaz na odeslanou dávku, který dostává poskytovatel při kontrole stavu, stažení výsledků a zrušení.
/// </summary>
public sealed record AIBatchHandle(string ProviderBatchId, AIModelType Type, IReadOnlyList<string>? OrderedCustomIds);

/// <summary>
/// Stav dávky u poskytovatele.
/// </summary>
public enum AIBatchProviderState
{
    /// <summary>Ve frontě nebo zpracovává se.</summary>
    InProgress,

    /// <summary>Dokončeno, výsledky jsou k dispozici (jednotlivé požadavky mohly i selhat).</summary>
    Ended,

    /// <summary>Dávka jako celek selhala nebo vypršela, výsledky nejsou.</summary>
    Failed,

    /// <summary>Zrušeno bez výsledků.</summary>
    Cancelled,
}

public sealed record AIBatchProviderStatus(AIBatchProviderState State, int? Succeeded = null, int? Failed = null, string? Error = null);

/// <summary>
/// Poskytovatel, který podporuje asynchronní Batch API (typicky za poloviční cenu, výsledky do 24 h).
/// </summary>
public interface IAIBatchProvider
{
    /// <summary>Poskytovatel umí i embeddingové dávky.</summary>
    bool SupportsEmbeddingBatches { get; }

    /// <summary>Odešle chatovou dávku.</summary>
    Task<AIBatchSubmission> SubmitChatAsync(AIConnectionContext connection, string modelName, IReadOnlyList<AIBatchRequest> requests, CancellationToken cancellationToken);

    /// <summary>Odešle embeddingovou dávku (jen když <see cref="SupportsEmbeddingBatches"/>).</summary>
    Task<AIBatchSubmission> SubmitEmbeddingsAsync(AIConnectionContext connection, string modelName, IReadOnlyList<AIEmbeddingBatchRequest> requests, CancellationToken cancellationToken);

    Task<AIBatchProviderStatus> GetStatusAsync(AIConnectionContext connection, AIBatchHandle batch, CancellationToken cancellationToken);

    IAsyncEnumerable<AIBatchResult> GetResultsAsync(AIConnectionContext connection, AIBatchHandle batch, CancellationToken cancellationToken);

    Task CancelAsync(AIConnectionContext connection, AIBatchHandle batch, CancellationToken cancellationToken);
}

/// <summary>
/// Odesílání a evidence dávek. Stav kontroluje úloha na pozadí a hotové výsledky předá handleru modulu.
/// </summary>
public interface IAIBatchManager
{
    /// <summary>
    /// Odešle chatovou dávku na model z katalogu (chatový model se schopností <see cref="AICapabilities.Batch"/>).
    /// </summary>
    /// <param name="handlerName">Název <see cref="IAIBatchResultHandler"/>, který dostane výsledky.</param>
    /// <param name="reference">Volitelný údaj pro modul (např. ID obsahu), vrátí se v <see cref="AIBatchJob.Reference"/>.</param>
    /// <exception cref="AIModelNotAvailableException">Model není dostupný nebo dávky nepodporuje.</exception>
    Task<AIBatchJob> SubmitAsync(string modelId, IReadOnlyList<AIBatchRequest> requests, string handlerName, string? reference = null);

    /// <summary>
    /// Odešle embeddingovou dávku (embeddingový model se schopností <see cref="AICapabilities.Batch"/>).
    /// Handler dostane vektory v <see cref="AIBatchResult.Embedding"/>.
    /// </summary>
    /// <exception cref="AIModelNotAvailableException">Model není dostupný nebo embeddingové dávky nepodporuje.</exception>
    Task<AIBatchJob> SubmitEmbeddingsAsync(string modelId, IReadOnlyList<AIEmbeddingBatchRequest> requests, string handlerName, string? reference = null);

    Task<IReadOnlyList<AIBatchJob>> GetJobsAsync();

    Task<AIBatchJob?> GetJobAsync(string jobId);

    Task CancelAsync(string jobId);

    /// <summary>Zkontroluje rozpracované dávky a doručí hotové výsledky. Volá ho úloha na pozadí.</summary>
    Task ProcessPendingAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Handler modulu, který zpracuje výsledky dávky. Registruje se v DI jako <c>IAIBatchResultHandler</c>.
/// </summary>
public interface IAIBatchResultHandler
{
    /// <summary>Unikátní název, uvádí se při odeslání dávky (např. <c>"MyModule.Translations"</c>).</summary>
    string Name { get; }

    /// <summary>
    /// Zpracuje výsledky. Při výjimce se zpracování zopakuje při další kontrole (max. 5×),
    /// handler proto má být idempotentní.
    /// </summary>
    Task HandleResultsAsync(AIBatchJob job, IAsyncEnumerable<AIBatchResult> results, CancellationToken cancellationToken);

    /// <summary>Dávka jako celek selhala, vypršela nebo byla zrušena bez výsledků.</summary>
    Task HandleFailureAsync(AIBatchJob job, CancellationToken cancellationToken) => Task.CompletedTask;
}
