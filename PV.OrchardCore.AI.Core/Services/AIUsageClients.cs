using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.Services;

/// <summary>
/// Komu a kterému modelu se spotřeba klienta připisuje.
/// </summary>
/// <param name="Recorder">Sběr spotřeby aktuálního scope.</param>
/// <param name="ModuleId">ID modulu, který si klienta vyžádal.</param>
/// <param name="ConnectionName">Technický název připojení.</param>
/// <param name="ModelName">ID modelu u poskytovatele.</param>
/// <param name="ModelType">Druh modelu.</param>
internal sealed record AIUsageContext(
    IAIUsageRecorder Recorder,
    string ModuleId,
    string ConnectionName,
    string ModelName,
    AIModelType ModelType)
{
    /// <summary>Zaznamená jedno dokončené volání.</summary>
    /// <param name="usage">Spotřeba od poskytovatele, nebo <c>null</c>, když ji neuvedl.</param>
    public void Record(UsageDetails? usage)
    {
        var tokens = AIUsageTokens.Read(usage);

        Recorder.Record(new AIUsageEntry(
            ModuleId,
            ConnectionName,
            ModelName,
            ModelType,
            IsBatch: false,
            Requests: 1,
            RequestsWithoutUsage: tokens is null ? 1 : 0,
            tokens?.Input ?? 0,
            tokens?.Output ?? 0));
    }
}

/// <summary>
/// Chatový klient, který zaznamenává spotřebu každého volání.
/// </summary>
internal sealed class UsageTrackingChatClient(IChatClient inner, AIUsageContext usage) : DelegatingChatClient(inner)
{
    /// <inheritdoc/>
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await base.GetResponseAsync(messages, options, cancellationToken);
        usage.Record(response.Usage);

        return response;
    }

    /// <inheritdoc/>
    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        UsageDetails? total = null;
        var started = false;

        try
        {
            await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
            {
                started = true;

                foreach (var content in update.Contents.OfType<UsageContent>())
                {
                    (total ??= new UsageDetails()).Add(content.Details);
                }

                yield return update;
            }
        }
        finally
        {
            // I přerušený stream (zavřený prohlížeč) poskytovatel účtuje; spotřebu ale hlásí až na konci.
            if (started)
            {
                usage.Record(total);
            }
        }
    }
}

/// <summary>
/// Generátor embeddingů, který zaznamenává spotřebu každého volání.
/// </summary>
internal sealed class UsageTrackingEmbeddingGenerator(IEmbeddingGenerator<string, Embedding<float>> inner, AIUsageContext usage)
    : DelegatingEmbeddingGenerator<string, Embedding<float>>(inner)
{
    /// <inheritdoc/>
    public override async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var result = await base.GenerateAsync(values, options, cancellationToken);
        usage.Record(result.Usage);

        return result;
    }
}

/// <summary>
/// Generátor obrázků, který zaznamenává spotřebu každého volání.
/// </summary>
internal sealed class UsageTrackingImageGenerator(IImageGenerator inner, AIUsageContext usage) : DelegatingImageGenerator(inner)
{
    /// <inheritdoc/>
    public override async Task<ImageGenerationResponse> GenerateAsync(ImageGenerationRequest request, ImageGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await base.GenerateAsync(request, options, cancellationToken);
        usage.Record(response.Usage);

        return response;
    }
}
