using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using OpenAI;
using PV.OrchardCore.AI.Core.Models;
using PV.OrchardCore.AI.Core.Services;

namespace PV.OrchardCore.AI.Core.Providers;

/// <summary>
/// Univerzální poskytovatel pro API kompatibilní s OpenAI: OpenAI, Azure OpenAI (v1 API), LiteLLM,
/// Ollama (<c>/v1</c>), LM Studio, vLLM, llama.cpp server, LocalAI…
/// Stačí zadat URL a případně přihlašovací údaje.
/// </summary>
public sealed partial class OpenAICompatibleProvider : IAIProvider, IAIImageGenerationProvider
{
    public const string ProviderName = "OpenAICompatible";

    // Knihovna OpenAI vyžaduje neprázdný klíč i u serverů bez přihlášení; ty hlavičku ignorují.
    private const string NoKeyPlaceholder = "no-key";

    public string Name => ProviderName;

    public string DisplayName => "OpenAI-compatible API";

    public string? DefaultEndpoint => null;

    public bool SupportsEmbeddings => true;

    public bool RequiresApiKey => false;

    public IChatClient CreateChatClient(AIConnectionContext connection, string modelName)
        => CreateClient(connection).GetChatClient(modelName).AsIChatClient();

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AIConnectionContext connection, string modelName)
        => CreateClient(connection).GetEmbeddingClient(modelName).AsIEmbeddingGenerator();

    /// <summary>
    /// Generátor obrázků přes <c>/images/generations</c> (OpenAI DALL·E, gpt-image; LiteLLM a další proxy).
    /// DALL·E vrací ve výchozím stavu URL obrázku, gpt-image data v base64.
    /// </summary>
    public IImageGenerator CreateImageGenerator(AIConnectionContext connection, string modelName)
        => CreateClient(connection).GetImageClient(modelName).AsIImageGenerator();

    public async Task<IReadOnlyList<string>> ListModelsAsync(AIConnectionContext connection, CancellationToken cancellationToken)
    {
        var result = await CreateClient(connection).GetOpenAIModelClient().GetModelsAsync(cancellationToken);

        return result.Value
            .Select(m => m.Id)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static OpenAIClient CreateClient(AIConnectionContext context)
    {
        var connection = context.Connection;

        var options = new OpenAIClientOptions
        {
            Endpoint = new Uri(connection.Endpoint),
            NetworkTimeout = TimeSpan.FromSeconds(connection.TimeoutSeconds),
        };

        var key = NoKeyPlaceholder;

        switch (connection.CredentialType)
        {
            case AICredentialType.BearerToken when !string.IsNullOrEmpty(context.Secret):
                key = context.Secret;
                break;

            case AICredentialType.CustomHeader when !string.IsNullOrEmpty(connection.HeaderName) && !string.IsNullOrEmpty(context.Secret):
                options.AddPolicy(new StaticHeaderPolicy(connection.HeaderName, context.Secret), PipelinePosition.PerCall);
                break;
        }

        return new OpenAIClient(new ApiKeyCredential(key), options);
    }

    /// <summary>
    /// Přidá ke každému požadavku pevnou hlavičku (přihlášení přes vlastní hlavičku).
    /// </summary>
    private sealed class StaticHeaderPolicy(string name, string value) : PipelinePolicy
    {
        public override void Process(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex)
        {
            message.Request.Headers.Set(name, value);
            ProcessNext(message, pipeline, currentIndex);
        }

        public override async ValueTask ProcessAsync(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex)
        {
            message.Request.Headers.Set(name, value);
            await ProcessNextAsync(message, pipeline, currentIndex);
        }
    }
}
