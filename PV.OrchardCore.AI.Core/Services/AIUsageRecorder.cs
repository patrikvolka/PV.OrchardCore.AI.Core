using System.Collections.Concurrent;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.Services;

/// <summary>
/// Sbírá spotřebu během požadavku (nebo úlohy na pozadí) a po jeho skončení ji uloží.
/// </summary>
public interface IAIUsageRecorder
{
    /// <summary>
    /// Zajistí uložení po skončení aktuálního scope. Volá se při vytvoření klienta, dokud scope určitě běží.
    /// </summary>
    void Attach();

    /// <summary>Zaznamená spotřebu. Nikdy nevyhodí výjimku a lze ji volat souběžně.</summary>
    /// <param name="entry">Změřené volání.</param>
    void Record(AIUsageEntry entry);
}

/// <summary>
/// Výchozí <see cref="IAIUsageRecorder"/>. Zapisuje v odložené úloze, tedy až po uzavření transakce požadavku.
/// </summary>
public sealed class AIUsageRecorder(ILogger<AIUsageRecorder> logger) : IAIUsageRecorder
{
    private readonly ConcurrentQueue<AIUsageEntry> _entries = new();
    private readonly Lock _lock = new();
    private bool _attached;

    /// <inheritdoc/>
    public void Attach()
    {
        lock (_lock)
        {
            if (_attached)
            {
                return;
            }

            if (ShellScope.Current is null)
            {
                logger.LogWarning("AI usage cannot be recorded outside of a shell scope.");
                return;
            }

            try
            {
                ShellScope.AddDeferredTask(SaveAsync);
                _attached = true;
            }
            catch (InvalidOperationException ex)
            {
                // Scope už končí; kvůli statistice nesmí volání AI selhat.
                logger.LogWarning(ex, "AI usage cannot be recorded because the shell scope is terminating.");
            }
        }
    }

    /// <inheritdoc/>
    public void Record(AIUsageEntry entry)
    {
        _entries.Enqueue(entry);
        Attach();
    }

    private async Task SaveAsync(ShellScope scope)
    {
        var entries = new List<AIUsageEntry>();
        while (_entries.TryDequeue(out var entry))
        {
            entries.Add(entry);
        }

        if (entries.Count == 0)
        {
            return;
        }

        try
        {
            await scope.ServiceProvider.GetRequiredService<IAIUsageStore>().AddAsync(entries);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogError(ex, "Saving AI usage failed ({Count} calls).", entries.Count);
        }
    }
}

/// <summary>
/// Převod spotřeby z <c>Microsoft.Extensions.AI</c> na vstupní a výstupní tokeny.
/// </summary>
internal static class AIUsageTokens
{
    /// <summary>Spočítá vstupní a výstupní tokeny.</summary>
    /// <param name="usage">Spotřeba od poskytovatele.</param>
    /// <returns>Tokeny, nebo <c>null</c>, když poskytovatel spotřebu neuvedl.</returns>
    public static (long Input, long Output)? Read(UsageDetails? usage)
    {
        if (usage is null || (usage.InputTokenCount is null && usage.OutputTokenCount is null && usage.TotalTokenCount is null))
        {
            return null;
        }

        var toolInput = usage.AdditionalCounts is not null && usage.AdditionalCounts.TryGetValue("ToolUsePromptTokenCount", out var count) ? count : 0;
        var input = (usage.InputTokenCount ?? 0) + toolInput;
        var output = usage.OutputTokenCount ?? 0;

        // Gemini uvádí tokeny uvažování mimo výstup, ale započítává je do celku a účtuje jako výstup.
        if (usage.TotalTokenCount is { } total && total > input + output)
        {
            if (usage.InputTokenCount is null)
            {
                input = total - output;
            }
            else
            {
                output = total - input;
            }
        }

        return (input, output);
    }
}
