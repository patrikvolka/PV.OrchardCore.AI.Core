using System.ClientModel;
using System.ClientModel.Primitives;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Batch;
using OpenAI.Files;
using PV.OrchardCore.AI.Core.Models;
using PV.OrchardCore.AI.Core.Services;

namespace PV.OrchardCore.AI.Core.Providers;

// BatchClient je v knihovně OpenAI označený jako experimentální (OPENAI001); používá se jeho protokolová vrstva (JSON).
#pragma warning disable OPENAI001

/// <summary>
/// Batch API ve formátu OpenAI: požadavky v souboru JSONL (<c>/files</c>, purpose <c>batch</c>) a dávka přes <c>/batches</c>.
/// Podporuje ho OpenAI, Azure OpenAI a LiteLLM; lokální servery (Ollama, LM Studio) obvykle ne – pak dávka skončí chybou.
/// </summary>
public sealed partial class OpenAICompatibleProvider : IAIBatchProvider
{
    private const string ChatEndpoint = "/v1/chat/completions";
    private const string EmbeddingsEndpoint = "/v1/embeddings";
    private const string CompletionWindow = "24h";

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public bool SupportsEmbeddingBatches => true;

    public Task<AIBatchSubmission> SubmitChatAsync(AIConnectionContext connection, string modelName, IReadOnlyList<AIBatchRequest> requests, CancellationToken cancellationToken)
    {
        var lines = requests.Select(r =>
        {
            var (system, turns) = BatchMessageMapper.Split(r);
            var messages = new List<object>();

            if (system is not null)
            {
                messages.Add(new { role = "system", content = system });
            }

            messages.AddRange(turns.Select(t => new { role = t.IsAssistant ? "assistant" : "user", content = t.Text }));

            return JsonSerializer.Serialize(new
            {
                custom_id = r.CustomId,
                method = "POST",
                url = ChatEndpoint,
                body = new
                {
                    model = modelName,
                    messages,
                    max_completion_tokens = r.Options?.MaxOutputTokens,
                },
            }, _jsonOptions);
        });

        return SubmitJsonlAsync(connection, lines, ChatEndpoint, cancellationToken);
    }

    public Task<AIBatchSubmission> SubmitEmbeddingsAsync(AIConnectionContext connection, string modelName, IReadOnlyList<AIEmbeddingBatchRequest> requests, CancellationToken cancellationToken)
    {
        var lines = requests.Select(r => JsonSerializer.Serialize(new
        {
            custom_id = r.CustomId,
            method = "POST",
            url = EmbeddingsEndpoint,
            body = new { model = modelName, input = r.Text },
        }, _jsonOptions));

        return SubmitJsonlAsync(connection, lines, EmbeddingsEndpoint, cancellationToken);
    }

    public async Task<AIBatchProviderStatus> GetStatusAsync(AIConnectionContext connection, AIBatchHandle batchHandle, CancellationToken cancellationToken)
    {
        using var batch = await GetBatchJsonAsync(CreateClient(connection), batchHandle.ProviderBatchId, cancellationToken);
        var root = batch.RootElement;

        var status = GetString(root, "status");
        var hasOutput = GetString(root, "output_file_id") is not null || GetString(root, "error_file_id") is not null;

        int? succeeded = null, failed = null;
        if (root.TryGetProperty("request_counts", out var counts) && counts.ValueKind == JsonValueKind.Object)
        {
            succeeded = GetInt(counts, "completed");
            failed = GetInt(counts, "failed");
        }

        return status switch
        {
            "completed" => new AIBatchProviderStatus(AIBatchProviderState.Ended, succeeded, failed),

            // Zrušená / vypršelá dávka může mít částečné výsledky – ty doručit.
            "cancelled" or "expired" when hasOutput => new AIBatchProviderStatus(AIBatchProviderState.Ended, succeeded, failed),
            "cancelled" => new AIBatchProviderStatus(AIBatchProviderState.Cancelled, succeeded, failed),
            "expired" => new AIBatchProviderStatus(AIBatchProviderState.Failed, succeeded, failed, "The batch expired."),
            "failed" => new AIBatchProviderStatus(AIBatchProviderState.Failed, succeeded, failed, GetBatchError(root) ?? "The batch failed."),

            // validating, in_progress, finalizing, cancelling
            _ => new AIBatchProviderStatus(AIBatchProviderState.InProgress, succeeded, failed),
        };
    }

    public async IAsyncEnumerable<AIBatchResult> GetResultsAsync(
        AIConnectionContext connection,
        AIBatchHandle batchHandle,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var client = CreateClient(connection);

        string? outputFileId, errorFileId;
        using (var batch = await GetBatchJsonAsync(client, batchHandle.ProviderBatchId, cancellationToken))
        {
            outputFileId = GetString(batch.RootElement, "output_file_id");
            errorFileId = GetString(batch.RootElement, "error_file_id");
        }

        var fileClient = client.GetOpenAIFileClient();

        foreach (var fileId in new[] { outputFileId, errorFileId })
        {
            if (string.IsNullOrEmpty(fileId))
            {
                continue;
            }

            var content = await WithDetailsAsync("Downloading batch results (/files/{id}/content)", () => fileClient.DownloadFileAsync(fileId, cancellationToken));

            foreach (var line in content.Value.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                yield return ParseResultLine(line, batchHandle.Type);
            }
        }
    }

    public async Task CancelAsync(AIConnectionContext connection, AIBatchHandle batchHandle, CancellationToken cancellationToken)
    {
        var operation = await WithDetailsAsync("Reading the batch (/batches/{id})", () =>
            CreateBatchOperation.RehydrateAsync(CreateClient(connection).GetBatchClient(), batchHandle.ProviderBatchId, cancellationToken));

        await WithDetailsAsync("Cancelling the batch (/batches/{id}/cancel)", () => operation.CancelAsync(ToRequestOptions(cancellationToken)));
    }

    private static async Task<AIBatchSubmission> SubmitJsonlAsync(AIConnectionContext connection, IEnumerable<string> lines, string endpoint, CancellationToken cancellationToken)
    {
        var client = CreateClient(connection);

        var jsonl = new StringBuilder();
        foreach (var line in lines)
        {
            jsonl.Append(line).Append('\n');
        }

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonl.ToString()));

        ClientResult<OpenAIFile> file;
        try
        {
            file = await client.GetOpenAIFileClient().UploadFileAsync(
                stream,
                $"pv-ai-batch-{Guid.NewGuid():n}.jsonl",
                FileUploadPurpose.Batch,
                cancellationToken);
        }
        catch (ClientResultException ex) when (ex.Status is 404 or 405 or 501)
        {
            // Např. Gemini v režimu kompatibility s OpenAI: /batches má, ale /files ne.
            throw new InvalidOperationException(
                $"The endpoint does not support file uploads for the Batch API (HTTP {ex.Status} on /files). " +
                "Disable batches for the models of this connection; for Gemini use the native Google provider, which supports batches.", ex);
        }
        catch (ClientResultException ex)
        {
            throw new InvalidOperationException($"Uploading the batch file (/files) failed: HTTP {ex.Status} {ex.GetRawResponse()?.Content}".TrimEnd(), ex);
        }

        var body = BinaryContent.Create(BinaryData.FromObjectAsJson(new
        {
            input_file_id = file.Value.Id,
            endpoint,
            completion_window = CompletionWindow,
        }));

        var operation = await WithDetailsAsync("Creating the batch (/batches)", () =>
            client.GetBatchClient().CreateBatchAsync(body, waitUntilCompleted: false, ToRequestOptions(cancellationToken)));

        return new AIBatchSubmission(operation.BatchId);
    }

    private static async Task<JsonDocument> GetBatchJsonAsync(OpenAIClient client, string batchId, CancellationToken cancellationToken)
    {
        var result = await WithDetailsAsync("Reading the batch status (/batches/{id})", () =>
            client.GetBatchClient().GetBatchAsync(batchId, ToRequestOptions(cancellationToken)));

        return JsonDocument.Parse(result.GetRawResponse().Content.ToMemory());
    }

    /// <summary>
    /// Doplní k chybě API krok, HTTP stav a tělo odpovědi – <see cref="ClientResultException"/> sama hlásí jen „Service request failed.“.
    /// </summary>
    private static async Task<T> WithDetailsAsync<T>(string step, Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (ClientResultException ex)
        {
            var content = ex.GetRawResponse()?.Content?.ToString();
            if (content is { Length: > 1000 })
            {
                content = content[..1000] + "…";
            }

            throw new InvalidOperationException($"{step} failed: HTTP {ex.Status} {content}".TrimEnd(), ex);
        }
    }

    private static AIBatchResult ParseResultLine(string line, AIModelType type)
    {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        var customId = GetString(root, "custom_id") ?? string.Empty;

        if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
        {
            return new AIBatchResult(customId, false, null, GetString(error, "message") ?? error.GetRawText());
        }

        if (!root.TryGetProperty("response", out var response) || response.ValueKind != JsonValueKind.Object ||
            !response.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Object)
        {
            return new AIBatchResult(customId, false, null, "missing response");
        }

        var statusCode = GetInt(response, "status_code") ?? 200;
        if (statusCode >= 400)
        {
            var message = body.TryGetProperty("error", out var bodyError) && bodyError.ValueKind == JsonValueKind.Object
                ? GetString(bodyError, "message")
                : null;

            return new AIBatchResult(customId, false, null, message ?? $"HTTP {statusCode}");
        }

        var usage = ReadUsage(body);

        if (type == AIModelType.Embedding)
        {
            if (body.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0 &&
                data[0].TryGetProperty("embedding", out var embedding) && embedding.ValueKind == JsonValueKind.Array)
            {
                return new AIBatchResult(customId, true, null, null, embedding.EnumerateArray().Select(v => v.GetSingle()).ToArray()) { Usage = usage };
            }

            return new AIBatchResult(customId, false, null, "empty embedding") { Usage = usage };
        }

        if (body.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0 &&
            choices[0].TryGetProperty("message", out var message2) && message2.ValueKind == JsonValueKind.Object)
        {
            var text = GetString(message2, "content");
            if (!string.IsNullOrEmpty(text))
            {
                return new AIBatchResult(customId, true, text, null) { Usage = usage };
            }
        }

        return new AIBatchResult(customId, false, null, "empty response") { Usage = usage };
    }

    /// <summary>Spotřeba z těla odpovědi (<c>usage</c>), nebo <c>null</c>, když chybí.</summary>
    private static UsageDetails? ReadUsage(JsonElement body)
    {
        if (!body.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new UsageDetails
        {
            InputTokenCount = GetInt(usage, "prompt_tokens"),
            OutputTokenCount = GetInt(usage, "completion_tokens"),
            TotalTokenCount = GetInt(usage, "total_tokens"),
        };
    }

    private static string? GetBatchError(JsonElement root)
    {
        if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object &&
            errors.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
        {
            return GetString(data[0], "message");
        }

        return null;
    }

    private static string? GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? GetInt(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static RequestOptions ToRequestOptions(CancellationToken cancellationToken) => new() { CancellationToken = cancellationToken };
}
