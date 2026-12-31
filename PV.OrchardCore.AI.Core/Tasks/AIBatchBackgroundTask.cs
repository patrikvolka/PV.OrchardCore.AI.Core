using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using PV.OrchardCore.AI.Core.Services;

namespace PV.OrchardCore.AI.Core.Tasks;

/// <summary>
/// Každých 5 minut zkontroluje rozpracované AI dávky a hotové výsledky předá handlerům modulů.
/// </summary>
[BackgroundTask(
    Title = "AI batch processing",
    Schedule = "*/5 * * * *",
    Description = "Checks pending AI batches and delivers finished results to module handlers.")]
public sealed class AIBatchBackgroundTask : IBackgroundTask
{
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<IAIBatchManager>().ProcessPendingAsync(cancellationToken);
}
