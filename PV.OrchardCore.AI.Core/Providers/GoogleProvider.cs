using System.Runtime.CompilerServices;
using Google.GenAI;
using Google.GenAI.Types;
using Microsoft.Extensions.AI;
using PV.OrchardCore.AI.Core.Models;
using PV.OrchardCore.AI.Core.Services;

namespace PV.OrchardCore.AI.Core.Providers;

/// <summary>
/// Nativní poskytovatel Google Gemini (Gemini Developer API s API klíčem) přes oficiální SDK Google.GenAI,
/// včetně Batch API (inline požadavky).
/// </summary>
public sealed class GoogleProvider : IAIProvider, IAIBatchProvider, IAIImageGenerationProvider
{
    public const string ProviderName = "Google";

    private const string ModelPrefix = "models/";

    // Gemini vrací inline odpovědi ve stejném pořadí jako požadavky; ID požadavku nese navíc metadata.
    private const string CustomIdMetadataKey = "custom_id";

    // Verze REST API pro přímé čtení výsledků embeddingových dávek (viz GetEmbeddingResultsAsync).
    private const string ApiVersion = "v1beta";

    private static readonly HttpClient _httpClient = new() { Timeout = Timeout.InfiniteTimeSpan };

    public string Name => ProviderName;

    public string DisplayName => "Google (Gemini)";

    public string? DefaultEndpoint => "https://generativelanguage.googleapis.com";

    public bool SupportsEmbeddings => true;

    public bool RequiresApiKey => true;

    public IChatClient CreateChatClient(AIConnectionContext connection, string modelName)
        => CreateClient(connection).AsIChatClient(modelName);

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AIConnectionContext connection, string modelName)
        => CreateClient(connection).AsIEmbeddingGenerator(modelName);

    /// <summary>
    /// Generátor obrázků Imagen (<c>models.generateImages</c>). Modely Gemini „…-image“ generují obrázky
    /// přes generateContent a patří do katalogu jako typ Chat.
    /// </summary>
    public IImageGenerator CreateImageGenerator(AIConnectionContext connection, string modelName)
        => CreateClient(connection).AsIImageGenerator(modelName);

    public async Task<IReadOnlyList<string>> ListModelsAsync(AIConnectionContext connection, CancellationToken cancellationToken)
    {
        var models = new List<string>();
        var pager = await CreateClient(connection).Models.ListAsync(cancellationToken: cancellationToken);

        await foreach (var model in pager.WithCancellation(cancellationToken))
        {
            if (string.IsNullOrWhiteSpace(model.Name))
            {
                continue;
            }

            models.Add(model.Name.StartsWith(ModelPrefix, StringComparison.Ordinal) ? model.Name[ModelPrefix.Length..] : model.Name);
        }

        return models
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public bool SupportsEmbeddingBatches => true;

    public async Task<AIBatchSubmission> SubmitChatAsync(AIConnectionContext connection, string modelName, IReadOnlyList<AIBatchRequest> requests, CancellationToken cancellationToken)
    {
        var job = await CreateClient(connection).Batches.CreateAsync(
            model: modelName,
            src: new BatchJobSource { InlinedRequests = requests.Select(ToInlinedRequest).ToList() },
            config: new CreateBatchJobConfig(),
            cancellationToken: cancellationToken);

        return new AIBatchSubmission(job.Name ?? throw new InvalidOperationException("Gemini did not return the batch name."));
    }

    public async Task<AIBatchSubmission> SubmitEmbeddingsAsync(AIConnectionContext connection, string modelName, IReadOnlyList<AIEmbeddingBatchRequest> requests, CancellationToken cancellationToken)
    {
        var job = await CreateClient(connection).Batches.CreateEmbeddingsAsync(
            model: modelName,
            src: new EmbeddingsBatchJobSource
            {
                InlinedRequests = new EmbedContentBatch
                {
                    Contents = requests.Select(r => new Content { Parts = [new Part { Text = r.Text }] }).ToList(),
                },
            },
            config: new CreateEmbeddingsBatchJobConfig(),
            cancellationToken: cancellationToken);

        // Embeddingové odpovědi nenesou ID požadavku – párují se podle pořadí.
        return new AIBatchSubmission(
            job.Name ?? throw new InvalidOperationException("Gemini did not return the batch name."),
            requests.Select(r => r.CustomId).ToList());
    }

    public async Task<AIBatchProviderStatus> GetStatusAsync(AIConnectionContext connection, AIBatchHandle batchHandle, CancellationToken cancellationToken)
    {
        var job = await CreateClient(connection).Batches.GetAsync(name: batchHandle.ProviderBatchId, cancellationToken: cancellationToken);

        var state = job.State;

        if (state == JobState.JobStateSucceeded || state == JobState.JobStatePartiallySucceeded)
        {
            return new AIBatchProviderStatus(AIBatchProviderState.Ended);
        }

        if (state == JobState.JobStateFailed)
        {
            return new AIBatchProviderStatus(AIBatchProviderState.Failed, Error: job.Error?.Message ?? "The batch failed.");
        }

        if (state == JobState.JobStateExpired)
        {
            return new AIBatchProviderStatus(AIBatchProviderState.Failed, Error: "The batch expired.");
        }

        if (state == JobState.JobStateCancelled)
        {
            return new AIBatchProviderStatus(AIBatchProviderState.Cancelled);
        }

        return new AIBatchProviderStatus(AIBatchProviderState.InProgress);
    }

    public async IAsyncEnumerable<AIBatchResult> GetResultsAsync(
        AIConnectionContext connection,
        AIBatchHandle batchHandle,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var job = await CreateClient(connection).Batches.GetAsync(name: batchHandle.ProviderBatchId, cancellationToken: cancellationToken);

        if (batchHandle.Type == AIModelType.Embedding)
        {
            // Google.GenAI 2.2.0 načte výsledky embeddingové dávky jako odpovědi GenerateContent a vektory zahodí
            // (Gemini je vrací pod "inlinedResponses"). Proto se čtou přímo z REST API.
            foreach (var result in await GetEmbeddingResultsAsync(connection, batchHandle, cancellationToken))
            {
                yield return result;
            }

            yield break;
        }

        var responses = job.Dest?.InlinedResponses ?? [];

        if (responses.Count == 0)
        {
            throw new InvalidOperationException($"Gemini returned no inline results. Destination: {Describe(job.Dest)}");
        }

        for (var i = 0; i < responses.Count; i++)
        {
            var item = responses[i];
            var customId = item.Metadata is not null && item.Metadata.TryGetValue(CustomIdMetadataKey, out var id) ? id : $"#{i}";

            if (item.Error is not null)
            {
                yield return new AIBatchResult(customId, false, null, item.Error.Message ?? "error");
                continue;
            }

            var parts = item.Response?.Candidates?.FirstOrDefault()?.Content?.Parts;
            var text = parts is null ? null : string.Concat(parts.Where(p => p.Thought != true).Select(p => p.Text));

            yield return string.IsNullOrEmpty(text)
                ? new AIBatchResult(customId, false, null, "empty response")
                : new AIBatchResult(customId, true, text, null);
        }
    }

    public async Task CancelAsync(AIConnectionContext connection, AIBatchHandle batchHandle, CancellationToken cancellationToken)
        => await CreateClient(connection).Batches.CancelAsync(name: batchHandle.ProviderBatchId, cancellationToken: cancellationToken);

    private async Task<List<AIBatchResult>> GetEmbeddingResultsAsync(AIConnectionContext connection, AIBatchHandle batchHandle, CancellationToken cancellationToken)
    {
        var baseUrl = (string.IsNullOrWhiteSpace(connection.Connection.Endpoint) ? DefaultEndpoint! : connection.Connection.Endpoint).TrimEnd('/');

        using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/{ApiVersion}/{batchHandle.ProviderBatchId}");
        request.Headers.Add("x-goog-api-key", connection.Secret);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(connection.Connection.TimeoutSeconds));

        using var response = await _httpClient.SendAsync(request, cts.Token);
        var body = await response.Content.ReadAsStringAsync(cts.Token);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Gemini batch request failed: HTTP {(int)response.StatusCode} {Truncate(body)}");
        }

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var items = FindArray(document.RootElement, "inlinedResponses")
            ?? throw new InvalidOperationException($"Gemini returned no inline embedding results: {Truncate(body)}");

        var ids = batchHandle.OrderedCustomIds ?? [];
        var results = new List<AIBatchResult>();
        var index = 0;

        foreach (var item in items.EnumerateArray())
        {
            var customId = index < ids.Count ? ids[index] : $"#{index}";
            index++;

            if (item.TryGetProperty("error", out var error) && error.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                var message = error.TryGetProperty("message", out var m) ? m.GetString() : null;
                results.Add(new AIBatchResult(customId, false, null, message ?? error.GetRawText()));
                continue;
            }

            var values = FindEmbeddingValues(item);
            results.Add(values is { Length: > 0 }
                ? new AIBatchResult(customId, true, null, null, values)
                : new AIBatchResult(customId, false, null, "empty embedding"));
        }

        return results;
    }

    /// <summary>Najde první pole s daným názvem (Gemini ho vnořuje: inlinedResponses.inlinedResponses).</summary>
    private static System.Text.Json.JsonElement? FindArray(System.Text.Json.JsonElement element, string name)
    {
        if (element.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (property.NameEquals(name) && property.Value.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                return property.Value;
            }

            if (FindArray(property.Value, name) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>Vektor z položky výsledku: response.embedding.values, případně response.embeddings[0].values.</summary>
    private static float[]? FindEmbeddingValues(System.Text.Json.JsonElement item)
    {
        var source = item.TryGetProperty("response", out var response) ? response : item;

        if (source.TryGetProperty("embedding", out var embedding) && embedding.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            return ReadValues(embedding);
        }

        if (source.TryGetProperty("embeddings", out var embeddings) && embeddings.ValueKind == System.Text.Json.JsonValueKind.Array && embeddings.GetArrayLength() > 0)
        {
            return ReadValues(embeddings[0]);
        }

        return null;

        static float[]? ReadValues(System.Text.Json.JsonElement embedding)
            => embedding.TryGetProperty("values", out var values) && values.ValueKind == System.Text.Json.JsonValueKind.Array
                ? values.EnumerateArray().Select(v => v.GetSingle()).ToArray()
                : null;
    }

    private static string Truncate(string value) => value.Length > 1500 ? value[..1500] + "…" : value;

    private static string Describe(object? value)
    {
        if (value is null)
        {
            return "null";
        }

        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(value, value.GetType());
            return json.Length > 1500 ? json[..1500] + "…" : json;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return $"(cannot serialize: {ex.Message})";
        }
    }

    private static InlinedRequest ToInlinedRequest(AIBatchRequest request)
    {
        var (system, turns) = BatchMessageMapper.Split(request);

        return new InlinedRequest
        {
            Contents = turns
                .Select(t => new Content
                {
                    Role = t.IsAssistant ? "model" : "user",
                    Parts = [new Part { Text = t.Text }],
                })
                .ToList(),
            Config = new GenerateContentConfig
            {
                SystemInstruction = system is null ? null : new Content { Parts = [new Part { Text = system }] },
                MaxOutputTokens = request.Options?.MaxOutputTokens,
            },
            Metadata = new Dictionary<string, string> { [CustomIdMetadataKey] = request.CustomId },
        };
    }

    private Client CreateClient(AIConnectionContext context) => new(
        apiKey: context.Secret,
        httpOptions: new HttpOptions
        {
            BaseUrl = string.IsNullOrWhiteSpace(context.Connection.Endpoint) ? DefaultEndpoint : context.Connection.Endpoint,
            // SDK jinak použije „v1“, kde Gemini odmítá systémové instrukce (ChatOptions.Instructions):
            // „Developer instruction is not enabled for api version v1“.
            ApiVersion = ApiVersion,
            Timeout = context.Connection.TimeoutSeconds * 1000,
        });
}
