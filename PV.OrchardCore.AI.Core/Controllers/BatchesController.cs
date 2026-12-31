using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using PV.OrchardCore.AI.Core.Services;
using PV.OrchardCore.AI.Core.ViewModels;

namespace PV.OrchardCore.AI.Core.Controllers;

/// <summary>
/// Přehled AI dávek (Batch API) a jejich rušení.
/// </summary>
[Admin]
public sealed class BatchesController(
    IAIBatchManager batchManager,
    IAIConnectionStore store,
    IAuthorizationService authorizationService,
    INotifier notifier,
    IHtmlLocalizer<BatchesController> htmlLocalizer,
    ILogger<BatchesController> logger) : Controller
{
    private readonly IHtmlLocalizer H = htmlLocalizer;

    public async Task<IActionResult> Index()
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var connections = (await store.GetConnectionsAsync()).ToDictionary(c => c.Name, StringComparer.Ordinal);
        var jobs = await batchManager.GetJobsAsync();

        var model = new BatchesIndexViewModel
        {
            Jobs = jobs.Select(j => new BatchRowViewModel(
                j,
                connections.TryGetValue(j.ConnectionName, out var c) && !string.IsNullOrWhiteSpace(c.DisplayName) ? c.DisplayName : j.ConnectionName))
                .ToList(),
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(string id)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        try
        {
            await batchManager.CancelAsync(id);
            await notifier.SuccessAsync(H["Cancellation has been requested. Results of already finished requests will still be delivered."]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Cancelling the AI batch {JobId} failed.", id);
            await notifier.ErrorAsync(H["The batch could not be cancelled: {0}", ex.Message]);
        }

        return RedirectToAction(nameof(Index));
    }

    private Task<bool> CanManageAsync() => authorizationService.AuthorizeAsync(User, Permissions.ManageAIConnections);
}
