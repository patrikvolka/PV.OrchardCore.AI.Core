using Microsoft.Extensions.AI;
using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.Services;

public sealed class AIClientFactory(
    IAIConnectionStore store,
    IEnumerable<IAIProvider> providers) : IAIClientFactory
{
    public async Task<IChatClient> GetChatClientAsync(string modelId)
    {
        var resolved = await AIModelResolver.ResolveAsync(store, providers, modelId, AIModelType.Chat);

        return resolved.Provider.CreateChatClient(resolved.Context, resolved.Model.ModelName);
    }

    public async Task<IEmbeddingGenerator<string, Embedding<float>>> GetEmbeddingGeneratorAsync(string modelId)
    {
        var resolved = await AIModelResolver.ResolveAsync(store, providers, modelId, AIModelType.Embedding);

        return resolved.Provider.CreateEmbeddingGenerator(resolved.Context, resolved.Model.ModelName);
    }

    /// <inheritdoc/>
    public async Task<IImageGenerator> GetImageGeneratorAsync(string modelId)
    {
        var resolved = await AIModelResolver.ResolveAsync(store, providers, modelId, AIModelType.Image);

        // Resolver ověřil, že poskytovatel rozhraní implementuje.
        return ((IAIImageGenerationProvider)resolved.Provider).CreateImageGenerator(resolved.Context, resolved.Model.ModelName);
    }
}

internal sealed record ResolvedAIModel(IAIProvider Provider, AIConnectionContext Context, AIModelEntry Model);

/// <summary>
/// Najde povolený model v katalogu včetně připojení, poskytovatele a dešifrovaného klíče.
/// </summary>
internal static class AIModelResolver
{
    public static async Task<ResolvedAIModel> ResolveAsync(
        IAIConnectionStore store,
        IEnumerable<IAIProvider> providers,
        string modelId,
        AIModelType type,
        bool requireEnabled = true)
    {
        if (string.IsNullOrEmpty(modelId))
        {
            throw new AIModelNotAvailableException(modelId ?? string.Empty, "no model selected");
        }

        var connections = await store.GetConnectionsAsync();

        foreach (var connection in connections)
        {
            var model = connection.Models.FirstOrDefault(m => m.Id == modelId);
            if (model is null)
            {
                continue;
            }

            if (requireEnabled && !connection.Enabled)
            {
                throw new AIModelNotAvailableException(modelId, $"connection '{connection.Name}' is disabled");
            }

            if (requireEnabled && !model.Enabled)
            {
                throw new AIModelNotAvailableException(modelId, "model is disabled");
            }

            if (model.Type != type)
            {
                throw new AIModelNotAvailableException(modelId, $"model is of type {model.Type}, {type} is required");
            }

            var provider = providers.FirstOrDefault(p => p.Name == connection.ProviderName)
                ?? throw new AIModelNotAvailableException(modelId, $"provider '{connection.ProviderName}' is not registered");

            if (type == AIModelType.Embedding && !provider.SupportsEmbeddings)
            {
                throw new AIModelNotAvailableException(modelId, $"provider '{provider.Name}' does not support embeddings");
            }

            if (type == AIModelType.Image && provider is not IAIImageGenerationProvider)
            {
                throw new AIModelNotAvailableException(modelId, $"provider '{provider.Name}' does not support image generation");
            }

            var secret = store.UnprotectSecret(connection);
            if (connection.CredentialType != AICredentialType.None && string.IsNullOrEmpty(secret))
            {
                throw new AIModelNotAvailableException(modelId, $"connection '{connection.Name}' has no usable credentials");
            }

            return new ResolvedAIModel(provider, new AIConnectionContext(connection, secret), model);
        }

        throw new AIModelNotAvailableException(modelId, "model is not in the catalog");
    }
}
