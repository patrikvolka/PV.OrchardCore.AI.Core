using OrchardCore.Data.Documents;
using OrchardCore.Documents;
using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.Services;

/// <summary>
/// Výsledky testovacích dávek z administrace (stránka Test). Drží se posledních několik dávek.
/// </summary>
public sealed class AITestBatchResultsDocument : Document
{
    public List<AITestBatchResult> Batches { get; set; } = [];
}

public sealed class AITestBatchResult
{
    public string JobId { get; set; } = string.Empty;

    public DateTime ReceivedUtc { get; set; }

    public List<string> Lines { get; set; } = [];
}

/// <summary>
/// Handler testovacích dávek: výsledky jen uloží pro zobrazení na stránce Test.
/// </summary>
public sealed class AITestBatchHandler(IDocumentManager<AITestBatchResultsDocument> documentManager) : IAIBatchResultHandler
{
    public const string HandlerName = "PV.OrchardCore.AI.Core.Test";

    private const int MaxStoredBatches = 10;
    private const int MaxTextLength = 500;

    public string Name => HandlerName;

    public async Task HandleResultsAsync(AIBatchJob job, IAsyncEnumerable<AIBatchResult> results, CancellationToken cancellationToken)
    {
        var lines = new List<string>();

        await foreach (var result in results.WithCancellation(cancellationToken))
        {
            lines.Add(Describe(result));
        }

        var document = await documentManager.GetOrCreateMutableAsync();
        document.Batches.RemoveAll(b => b.JobId == job.Id);
        document.Batches.Insert(0, new AITestBatchResult { JobId = job.Id, ReceivedUtc = DateTime.UtcNow, Lines = lines });

        if (document.Batches.Count > MaxStoredBatches)
        {
            document.Batches.RemoveRange(MaxStoredBatches, document.Batches.Count - MaxStoredBatches);
        }

        await documentManager.UpdateAsync(document);
    }

    private static string Describe(AIBatchResult result)
    {
        if (!result.Succeeded)
        {
            return $"{result.CustomId}: ✗ {result.Error}";
        }

        if (result.Embedding is { } embedding)
        {
            return $"{result.CustomId}: ✓ vector of {embedding.Length} values [{string.Join(", ", embedding.Take(4).Select(v => v.ToString("0.0000")))}, …]";
        }

        var text = result.Text ?? string.Empty;

        return $"{result.CustomId}: ✓ {(text.Length > MaxTextLength ? text[..MaxTextLength] + "…" : text)}";
    }
}
