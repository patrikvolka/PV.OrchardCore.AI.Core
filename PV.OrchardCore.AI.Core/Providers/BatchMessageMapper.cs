using Microsoft.Extensions.AI;
using PV.OrchardCore.AI.Core.Services;

namespace PV.OrchardCore.AI.Core.Providers;

/// <summary>
/// Převod zpráv <c>Microsoft.Extensions.AI</c> na jednoduchý tvar pro Batch API (systémový prompt + střídání user/assistant).
/// </summary>
internal static class BatchMessageMapper
{
    public static (string? System, List<(bool IsAssistant, string Text)> Turns) Split(AIBatchRequest request)
    {
        var system = new List<string>();

        if (!string.IsNullOrWhiteSpace(request.Options?.Instructions))
        {
            system.Add(request.Options.Instructions);
        }

        var turns = new List<(bool IsAssistant, string Text)>();

        foreach (var message in request.Messages)
        {
            var text = message.Text;
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            if (message.Role == ChatRole.System)
            {
                system.Add(text);
            }
            else
            {
                turns.Add((message.Role == ChatRole.Assistant, text));
            }
        }

        if (turns.Count == 0)
        {
            throw new ArgumentException($"Batch request '{request.CustomId}' contains no user message.");
        }

        return (system.Count > 0 ? string.Join("\n\n", system) : null, turns);
    }
}
