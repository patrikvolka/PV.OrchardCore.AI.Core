using System.Runtime.CompilerServices;
using Anthropic;
using Anthropic.Models.Messages;
using Microsoft.Extensions.AI;
using PV.OrchardCore.AI.Core.Services;
using Batches = Anthropic.Models.Messages.Batches;

namespace PV.OrchardCore.AI.Core.Providers;

/// <summary>
/// Nativní poskytovatel Anthropic (Claude) přes oficiální C# SDK, včetně Message Batches API.
/// Embeddingy Anthropic nenabízí.
/// </summary>
public sealed class AnthropicProvider : IAIProvider, IAIBatchProvider
{
    public const string ProviderName = "Anthropic";

    // Anthropic vyžaduje max_tokens u každého požadavku. Modul může hodnotu přepsat přes ChatOptions.MaxOutputTokens.
    private const int DefaultMaxOutputTokens = 16000;

    public string Name => ProviderName;

    public string DisplayName => "Anthropic (Claude)";

    public string? DefaultEndpoint => "https://api.anthropic.com";

    public bool SupportsEmbeddings => false;

    public bool RequiresApiKey => true;

    public IChatClient CreateChatClient(AIConnectionContext connection, string modelName)
        => CreateClient(connection).AsIChatClient(defaultModelId: modelName, defaultMaxOutputTokens: DefaultMaxOutputTokens);

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AIConnectionContext connection, string modelName)
        => throw new NotSupportedException("Anthropic does not provide embedding models.");

    public async Task<IReadOnlyList<string>> ListModelsAsync(AIConnectionContext connection, CancellationToken cancellationToken)
    {
        var page = await CreateClient(connection).Models.List(cancellationToken: cancellationToken);

        return page.Items
            .Select(m => m.ID)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public bool SupportsEmbeddingBatches => false;

    public async Task<AIBatchSubmission> SubmitChatAsync(AIConnectionContext connection, string modelName, IReadOnlyList<AIBatchRequest> requests, CancellationToken cancellationToken)
    {
        var batch = await CreateClient(connection).Messages.Batches.Create(new Batches.BatchCreateParams
        {
            Requests = requests.Select(r => ToBatchRequest(modelName, r)).ToList(),
        }, cancellationToken);

        return new AIBatchSubmission(batch.ID);
    }

    public Task<AIBatchSubmission> SubmitEmbeddingsAsync(AIConnectionContext connection, string modelName, IReadOnlyList<AIEmbeddingBatchRequest> requests, CancellationToken cancellationToken)
        => throw new NotSupportedException("Anthropic does not provide embedding models.");

    public async Task<AIBatchProviderStatus> GetStatusAsync(AIConnectionContext connection, AIBatchHandle batchHandle, CancellationToken cancellationToken)
    {
        var batch = await CreateClient(connection).Messages.Batches.Retrieve(batchHandle.ProviderBatchId, cancellationToken: cancellationToken);
        var counts = batch.RequestCounts;
        var failed = (int)(counts.Errored + counts.Canceled + counts.Expired);

        // "ended" = všechny požadavky doběhly (i zrušené či vypršelé); výsledky jsou k dispozici.
        return batch.ProcessingStatus == Batches.ProcessingStatus.Ended
            ? new AIBatchProviderStatus(AIBatchProviderState.Ended, (int)counts.Succeeded, failed)
            : new AIBatchProviderStatus(AIBatchProviderState.InProgress, (int)counts.Succeeded, failed);
    }

    public async IAsyncEnumerable<AIBatchResult> GetResultsAsync(
        AIConnectionContext connection,
        AIBatchHandle batchHandle,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var client = CreateClient(connection);

        await foreach (var item in client.Messages.Batches.ResultsStreaming(batchHandle.ProviderBatchId, cancellationToken: cancellationToken))
        {
            var result = item.Result;

            if (result.TryPickSucceeded(out var succeeded))
            {
                var text = string.Concat(succeeded.Message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
                yield return new AIBatchResult(item.CustomID, true, text, null) { Usage = ToUsageDetails(succeeded.Message.Usage) };
            }
            else if (result.TryPickErrored(out var errored))
            {
                yield return new AIBatchResult(item.CustomID, false, null, errored.Error.ToString());
            }
            else if (result.TryPickCanceled(out _))
            {
                yield return new AIBatchResult(item.CustomID, false, null, "canceled");
            }
            else
            {
                yield return new AIBatchResult(item.CustomID, false, null, "expired");
            }
        }
    }

    public async Task CancelAsync(AIConnectionContext connection, AIBatchHandle batchHandle, CancellationToken cancellationToken)
        => await CreateClient(connection).Messages.Batches.Cancel(batchHandle.ProviderBatchId, cancellationToken: cancellationToken);

    /// <summary>Převede spotřebu na společný typ. Anthropic uvádí tokeny z cache mimo <c>input_tokens</c>.</summary>
    private static UsageDetails ToUsageDetails(Usage usage) => new()
    {
        InputTokenCount = usage.InputTokens + (usage.CacheCreationInputTokens ?? 0) + (usage.CacheReadInputTokens ?? 0),
        CachedInputTokenCount = usage.CacheReadInputTokens,
        OutputTokenCount = usage.OutputTokens,
    };

    private static Batches.Request ToBatchRequest(string modelName, AIBatchRequest request)
    {
        var (system, turns) = BatchMessageMapper.Split(request);

        var parameters = new Batches.Params
        {
            Model = modelName,
            MaxTokens = request.Options?.MaxOutputTokens ?? DefaultMaxOutputTokens,
            Messages = turns
                .Select(t => t.IsAssistant
                    ? (MessageParam)new AssistantMessageParam { Content = t.Text }
                    : new UserMessageParam { Content = t.Text })
                .ToList(),
        };

        if (system is not null)
        {
            parameters = parameters with { System = system };
        }

        return new Batches.Request { CustomID = request.CustomId, Params = parameters };
    }

    private AnthropicClient CreateClient(AIConnectionContext context) => new()
    {
        ApiKey = context.Secret,
        BaseUrl = string.IsNullOrWhiteSpace(context.Connection.Endpoint) ? DefaultEndpoint! : context.Connection.Endpoint,
        Timeout = TimeSpan.FromSeconds(context.Connection.TimeoutSeconds),
    };
}
