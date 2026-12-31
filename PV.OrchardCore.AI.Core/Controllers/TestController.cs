using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Documents;
using PV.OrchardCore.AI.Core.Services;
using PV.OrchardCore.AI.Core.ViewModels;

namespace PV.OrchardCore.AI.Core.Controllers;

/// <summary>
/// Ověření připojení a modelů z administrace: prompt, embedding a malá testovací dávka.
/// </summary>
[Admin]
public sealed class TestController(
    IAIClientFactory clientFactory,
    IAIBatchManager batchManager,
    IDocumentManager<AITestBatchResultsDocument> testResults,
    IAuthorizationService authorizationService,
    INotifier notifier,
    IHtmlLocalizer<TestController> htmlLocalizer,
    ILogger<TestController> logger) : Controller
{
    private readonly IHtmlLocalizer H = htmlLocalizer;

    public async Task<IActionResult> Index()
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        return View(await PopulateAsync(new TestViewModel()));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Chat(TestViewModel model)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        await RunAsync(model, async () =>
        {
            using var client = await clientFactory.GetChatClientAsync(model.ChatModelId ?? string.Empty);
            var response = await client.GetResponseAsync(model.Prompt ?? string.Empty);

            return response.Text;
        });

        return View(nameof(Index), await PopulateAsync(model));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Embedding(TestViewModel model)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        await RunAsync(model, async () =>
        {
            using var generator = await clientFactory.GetEmbeddingGeneratorAsync(model.EmbeddingModelId ?? string.Empty);
            var embedding = await generator.GenerateVectorAsync(model.EmbeddingText ?? string.Empty);
            var values = embedding.ToArray();

            return $"{values.Length} values: [{string.Join(", ", values.Take(8).Select(v => v.ToString("0.0000")))}, …]";
        });

        return View(nameof(Index), await PopulateAsync(model));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChatBatch(TestViewModel model)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        await SubmitBatchAsync(() => batchManager.SubmitAsync(
            model.BatchChatModelId ?? string.Empty,
            [
                new AIBatchRequest { CustomId = "test-1", Messages = [new ChatMessage(ChatRole.User, "Write one word: hello.")] },
                new AIBatchRequest { CustomId = "test-2", Messages = [new ChatMessage(ChatRole.User, "What is 2 + 3? Answer with the number only.")] },
            ],
            AITestBatchHandler.HandlerName,
            reference: "test"));

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EmbeddingBatch(TestViewModel model)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        await SubmitBatchAsync(() => batchManager.SubmitEmbeddingsAsync(
            model.BatchEmbeddingModelId ?? string.Empty,
            [
                new AIEmbeddingBatchRequest { CustomId = "doc-1", Text = "Orchard Core is a modular CMS for .NET." },
                new AIEmbeddingBatchRequest { CustomId = "doc-2", Text = "Prague is the capital of the Czech Republic." },
            ],
            AITestBatchHandler.HandlerName,
            reference: "test"));

        return RedirectToAction(nameof(Index));
    }

    /// <summary>Zkontroluje dávky hned, bez čekání na úlohu na pozadí.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProcessNow()
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        await batchManager.ProcessPendingAsync(HttpContext.RequestAborted);
        await notifier.SuccessAsync(H["Pending batches have been checked."]);

        return RedirectToAction(nameof(Index));
    }

    private async Task RunAsync(TestViewModel model, Func<Task<string>> action)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            model.Output = await action();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The AI model test failed.");
            model.OutputError = ex.Message;
        }

        model.ElapsedMilliseconds = stopwatch.ElapsedMilliseconds;
    }

    private async Task SubmitBatchAsync(Func<Task<Models.AIBatchJob>> submit)
    {
        try
        {
            await submit();
            await notifier.SuccessAsync(H["The test batch has been submitted. Results usually arrive within minutes, at the latest within 24 hours."]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Submitting the test AI batch failed.");
            await notifier.ErrorAsync(H["The test batch could not be submitted: {0}", ex.Message]);
        }
    }

    private async Task<TestViewModel> PopulateAsync(TestViewModel model)
    {
        model.RecentBatches = (await batchManager.GetJobsAsync())
            .Where(j => j.HandlerName == AITestBatchHandler.HandlerName)
            .Take(10)
            .ToList();

        model.Results = (await testResults.GetOrCreateImmutableAsync()).Batches;

        return model;
    }

    private Task<bool> CanManageAsync() => authorizationService.AuthorizeAsync(User, Permissions.ManageAIConnections);
}
