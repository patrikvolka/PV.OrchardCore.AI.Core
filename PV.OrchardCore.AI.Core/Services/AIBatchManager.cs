using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using OrchardCore.Documents;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.Services;

public sealed partial class AIBatchManager(
    IDocumentManager<AIBatchJobsDocument> documentManager,
    IAIConnectionStore store,
    IEnumerable<IAIProvider> providers,
    IEnumerable<IAIBatchResultHandler> handlers,
    IAIUsageRecorder usageRecorder,
    IDistributedLock distributedLock,
    IClock clock,
    ILogger<AIBatchManager> logger) : IAIBatchManager
{
    private const string LockKey = "PV.OrchardCore.AI.Core.BatchProcessing";
    private const int MaxHandlerAttempts = 5;

    // Poskytovatelé garantují výsledek do 24 h; po týdnu bez konce dávku vzdáme.
    private static readonly TimeSpan MaxInProgressAge = TimeSpan.FromDays(7);

    // Dokončené dávky držet v přehledu 30 dní.
    private static readonly TimeSpan FinishedRetention = TimeSpan.FromDays(30);

    public Task<AIBatchJob> SubmitAsync(string modelId, IReadOnlyList<AIBatchRequest> requests, string handlerName, string? reference = null)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ValidateCustomIds(requests.Select(r => r.CustomId).ToList(), nameof(requests));

        return SubmitCoreAsync(
            modelId,
            AIModelType.Chat,
            requests.Count,
            handlerName,
            reference,
            (provider, context, modelName) => provider.SubmitChatAsync(context, modelName, requests, CancellationToken.None));
    }

    public Task<AIBatchJob> SubmitEmbeddingsAsync(string modelId, IReadOnlyList<AIEmbeddingBatchRequest> requests, string handlerName, string? reference = null)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ValidateCustomIds(requests.Select(r => r.CustomId).ToList(), nameof(requests));

        if (requests.Any(r => string.IsNullOrWhiteSpace(r.Text)))
        {
            throw new ArgumentException("Every document in the embedding batch must have a non-empty text.", nameof(requests));
        }

        return SubmitCoreAsync(
            modelId,
            AIModelType.Embedding,
            requests.Count,
            handlerName,
            reference,
            (provider, context, modelName) => provider.SubmitEmbeddingsAsync(context, modelName, requests, CancellationToken.None));
    }

    public async Task<IReadOnlyList<AIBatchJob>> GetJobsAsync()
    {
        var document = await documentManager.GetOrCreateImmutableAsync();

        return document.Jobs.OrderByDescending(j => j.CreatedUtc).ToList();
    }

    public async Task<AIBatchJob?> GetJobAsync(string jobId)
    {
        var document = await documentManager.GetOrCreateImmutableAsync();

        return document.Jobs.FirstOrDefault(j => j.Id == jobId);
    }

    public async Task CancelAsync(string jobId)
    {
        var document = await documentManager.GetOrCreateMutableAsync();
        var job = document.Jobs.FirstOrDefault(j => j.Id == jobId);

        if (job is null || job.Status != AIBatchJobStatus.InProgress)
        {
            return;
        }

        var resolved = await TryResolveAsync(job);
        if (resolved?.Provider is IAIBatchProvider batchProvider)
        {
            await batchProvider.CancelAsync(resolved.Context, ToHandle(job), CancellationToken.None);
        }

        // Výsledky už hotových požadavků se po skončení dávky ještě doručí handleru.
        job.CancelRequested = true;
        await documentManager.UpdateAsync(document);
    }

    public async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        // Na více instancích webu (farma) zpracovává dávky jen jedna.
        var (locker, locked) = await distributedLock.TryAcquireLockAsync(LockKey, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(30));
        if (!locked)
        {
            return;
        }

        await using var _ = locker;

        var document = await documentManager.GetOrCreateMutableAsync();
        var now = clock.UtcNow;

        foreach (var job in document.Jobs.Where(j => j.Status is AIBatchJobStatus.InProgress or AIBatchJobStatus.ResultsReady))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await ProcessJobAsync(job, now, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Processing the AI batch {JobId} failed.", job.Id);
                job.Error = ex.Message;
            }
        }

        document.Jobs.RemoveAll(j =>
            j.Status is AIBatchJobStatus.Processed or AIBatchJobStatus.Failed or AIBatchJobStatus.Cancelled &&
            (j.CompletedUtc ?? j.CreatedUtc) < now - FinishedRetention);

        await documentManager.UpdateAsync(document);
    }

    private async Task<AIBatchJob> SubmitCoreAsync(
        string modelId,
        AIModelType type,
        int requestCount,
        string handlerName,
        string? reference,
        Func<IAIBatchProvider, AIConnectionContext, string, Task<AIBatchSubmission>> submit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(handlerName);

        var resolved = await AIModelResolver.ResolveAsync(store, providers, modelId, type);

        if (resolved.Provider is not IAIBatchProvider batchProvider)
        {
            throw new AIModelNotAvailableException(modelId, $"provider '{resolved.Provider.Name}' does not support batches");
        }

        if (type == AIModelType.Embedding && !batchProvider.SupportsEmbeddingBatches)
        {
            throw new AIModelNotAvailableException(modelId, $"provider '{resolved.Provider.Name}' does not support embedding batches");
        }

        if (!resolved.Model.Capabilities.HasFlag(AICapabilities.Batch))
        {
            throw new AIModelNotAvailableException(modelId, "batch processing is not enabled for this model");
        }

        var submission = await submit(batchProvider, resolved.Context, resolved.Model.ModelName);

        var job = new AIBatchJob
        {
            Id = Guid.NewGuid().ToString("n"),
            ModelId = modelId,
            ConnectionName = resolved.Context.Connection.Name,
            ModelName = resolved.Model.ModelName,
            ProviderBatchId = submission.ProviderBatchId,
            Type = type,
            OrderedCustomIds = submission.OrderedCustomIds?.ToList(),
            HandlerName = handlerName,
            Reference = reference,
            RequestCount = requestCount,
            Status = AIBatchJobStatus.InProgress,
            CreatedUtc = clock.UtcNow,
        };

        var document = await documentManager.GetOrCreateMutableAsync();
        document.Jobs.Add(job);
        await documentManager.UpdateAsync(document);

        logger.LogInformation(
            "AI batch {JobId} submitted ({Type}, {Count} requests, model {Model}, handler {Handler}).",
            job.Id, type, requestCount, job.ModelName, handlerName);

        return job;
    }

    private async Task ProcessJobAsync(AIBatchJob job, DateTime now, CancellationToken cancellationToken)
    {
        var resolved = await TryResolveAsync(job);
        if (resolved?.Provider is not IAIBatchProvider batchProvider)
        {
            await FailAsync(job, now, "The connection or provider of the batch is no longer available.", cancellationToken);
            return;
        }

        var handle = ToHandle(job);

        if (job.Status == AIBatchJobStatus.InProgress)
        {
            var status = await batchProvider.GetStatusAsync(resolved.Context, handle, cancellationToken);
            job.LastCheckedUtc = now;
            job.SucceededCount = status.Succeeded ?? job.SucceededCount;
            job.FailedCount = status.Failed ?? job.FailedCount;

            switch (status.State)
            {
                case AIBatchProviderState.Ended:
                    job.Status = AIBatchJobStatus.ResultsReady;
                    break;

                case AIBatchProviderState.Failed:
                    await FailAsync(job, now, status.Error ?? "The batch failed at the provider.", cancellationToken);
                    return;

                case AIBatchProviderState.Cancelled:
                    job.Status = AIBatchJobStatus.Cancelled;
                    job.CompletedUtc = now;
                    job.OrderedCustomIds = null;
                    await NotifyFailureAsync(job, cancellationToken);
                    return;

                default:
                    if (now - job.CreatedUtc > MaxInProgressAge)
                    {
                        await FailAsync(job, now, "The batch did not finish in time.", cancellationToken);
                    }

                    return;
            }
        }

        // ResultsReady: doručit handleru.
        var handler = handlers.FirstOrDefault(h => h.Name == job.HandlerName);
        if (handler is null)
        {
            // Modul může být dočasně vypnutý – výsledky počkají.
            job.Error = $"Result handler '{job.HandlerName}' is not registered (is the module enabled?).";
            return;
        }

        var counter = new ResultCounter();

        try
        {
            job.HandlerAttempts++;

            var results = CountResultsAsync(batchProvider.GetResultsAsync(resolved.Context, handle, cancellationToken), counter, cancellationToken);

            await handler.HandleResultsAsync(job, results, cancellationToken);

            job.Status = AIBatchJobStatus.Processed;
            job.CompletedUtc = now;
            job.OrderedCustomIds = null;

            // Handler nemusí číst výsledky do konce; neúplnost hlásit jen při dočteném výčtu.
            job.Error = counter.Completed && counter.Count < job.RequestCount
                ? $"The provider returned only {counter.Count} of {job.RequestCount} results."
                : null;

            RecordUsage(job, handler, counter);

            logger.LogInformation("Results of the AI batch {JobId} were processed by the handler {Handler}.", job.Id, job.HandlerName);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Handler {Handler} failed to process the AI batch {JobId} (attempt {Attempt}).", job.HandlerName, job.Id, job.HandlerAttempts);
            job.Error = ex.Message;

            if (job.HandlerAttempts >= MaxHandlerAttempts)
            {
                job.Status = AIBatchJobStatus.Failed;
                job.CompletedUtc = now;
                job.OrderedCustomIds = null;

                // Poskytovatel dávku účtuje, i když ji modul nezpracoval.
                RecordUsage(job, handler, counter);
            }
        }
    }

    /// <summary>
    /// Zaznamená spotřebu dávky. Volá se až po posledním pokusu o zpracování, aby se při opakování nezapočítala víckrát.
    /// </summary>
    private void RecordUsage(AIBatchJob job, IAIBatchResultHandler handler, ResultCounter counter)
    {
        if (counter.Count == 0)
        {
            return;
        }

        usageRecorder.Record(new AIUsageEntry(
            AIClientFactory.GetModuleId(handler.GetType().Assembly),
            job.ConnectionName,
            job.ModelName,
            job.Type,
            IsBatch: true,
            counter.Count,
            counter.WithoutUsage,
            counter.InputTokens,
            counter.OutputTokens));
    }

    private async Task FailAsync(AIBatchJob job, DateTime now, string error, CancellationToken cancellationToken)
    {
        job.Status = AIBatchJobStatus.Failed;
        job.Error = error;
        job.CompletedUtc = now;
        job.OrderedCustomIds = null;

        await NotifyFailureAsync(job, cancellationToken);
    }

    private async Task NotifyFailureAsync(AIBatchJob job, CancellationToken cancellationToken)
    {
        var handler = handlers.FirstOrDefault(h => h.Name == job.HandlerName);
        if (handler is null)
        {
            return;
        }

        try
        {
            await handler.HandleFailureAsync(job, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Handler {Handler} failed to handle the failure of the AI batch {JobId}.", job.HandlerName, job.Id);
        }
    }

    private async Task<ResolvedAIModel?> TryResolveAsync(AIBatchJob job)
    {
        try
        {
            // Rozběhnutou dávku dokončit, i když správce mezitím model zakázal.
            return await AIModelResolver.ResolveAsync(store, providers, job.ModelId, job.Type, requireEnabled: false);
        }
        catch (AIModelNotAvailableException ex)
        {
            logger.LogWarning("AI batch {JobId}: {Reason}", job.Id, ex.Reason);
            return null;
        }
    }

    private static AIBatchHandle ToHandle(AIBatchJob job) => new(job.ProviderBatchId, job.Type, job.OrderedCustomIds);

    /// <summary>
    /// Počítá výsledky předávané handleru. Prázdný výsledek dávky je chyba poskytovatele (nebo jeho integrace),
    /// ne „hotovo“ – výjimka způsobí opakování místo tichého označení dávky jako zpracované.
    /// </summary>
    private static async IAsyncEnumerable<AIBatchResult> CountResultsAsync(
        IAsyncEnumerable<AIBatchResult> source,
        ResultCounter counter,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var result in source.WithCancellation(cancellationToken))
        {
            counter.Count++;

            if (AIUsageTokens.Read(result.Usage) is { } tokens)
            {
                counter.InputTokens += tokens.Input;
                counter.OutputTokens += tokens.Output;
            }
            else if (result.Succeeded)
            {
                // Selhané požadavky se neúčtují, chybějící spotřeba u nich nevadí.
                counter.WithoutUsage++;
            }

            yield return result;
        }

        if (counter.Count == 0)
        {
            throw new InvalidOperationException("The provider returned no results for the batch.");
        }

        counter.Completed = true;
    }

    private sealed class ResultCounter
    {
        public int Count { get; set; }

        public bool Completed { get; set; }

        public int WithoutUsage { get; set; }

        public long InputTokens { get; set; }

        public long OutputTokens { get; set; }
    }

    private static void ValidateCustomIds(IReadOnlyList<string> customIds, string paramName)
    {
        if (customIds.Count == 0)
        {
            throw new ArgumentException("The batch must contain at least one request.", paramName);
        }

        var invalid = customIds.FirstOrDefault(id => !CustomIdRegex().IsMatch(id ?? string.Empty));
        if (invalid is not null)
        {
            throw new ArgumentException($"Invalid CustomId '{invalid}'. Use 1-64 letters, digits, '-' or '_'.", paramName);
        }

        if (customIds.Distinct(StringComparer.Ordinal).Count() != customIds.Count)
        {
            throw new ArgumentException("CustomId values must be unique within the batch.", paramName);
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex CustomIdRegex();
}
