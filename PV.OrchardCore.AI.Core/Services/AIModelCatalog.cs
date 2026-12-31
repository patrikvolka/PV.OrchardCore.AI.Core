using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.Services;

public sealed class AIModelCatalog(IAIConnectionStore store) : IAIModelCatalog
{
    public async Task<IReadOnlyList<AIModelInfo>> GetEnabledModelsAsync(AIModelType type, AICapabilities required = AICapabilities.None)
    {
        var models = await GetAllEnabledAsync();

        return models
            .Where(m => m.Type == type && (m.Capabilities & required) == required)
            .ToList();
    }

    public async Task<AIModelInfo?> FindModelAsync(string modelId)
    {
        if (string.IsNullOrEmpty(modelId))
        {
            return null;
        }

        var models = await GetAllEnabledAsync();

        return models.FirstOrDefault(m => m.Id == modelId);
    }

    private async Task<List<AIModelInfo>> GetAllEnabledAsync()
    {
        var connections = await store.GetConnectionsAsync();

        return connections
            .Where(c => c.Enabled)
            .SelectMany(c => c.Models
                .Where(m => m.Enabled)
                .Select(m => ToInfo(c, m)))
            .OrderBy(m => m.ConnectionDisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(m => m.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    internal static AIModelInfo ToInfo(AIConnection connection, AIModelEntry model) => new(
        model.Id,
        connection.Name,
        string.IsNullOrWhiteSpace(connection.DisplayName) ? connection.Name : connection.DisplayName,
        model.ModelName,
        string.IsNullOrWhiteSpace(model.DisplayName) ? model.ModelName : model.DisplayName,
        model.Type,
        model.Capabilities,
        model.ContextWindow);
}
