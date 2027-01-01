using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.Environment.Extensions;
using PV.OrchardCore.AI.Core.Models;
using PV.OrchardCore.AI.Core.Services;
using PV.OrchardCore.AI.Core.ViewModels;

namespace PV.OrchardCore.AI.Core.Controllers;

/// <summary>
/// Statistika spotřeby tokenů s filtrem, grafy a exportem do CSV.
/// </summary>
[Admin]
public sealed class UsageController(
    IAIUsageStore usageStore,
    IAIConnectionStore connectionStore,
    IExtensionManager extensionManager,
    IAuthorizationService authorizationService,
    IStringLocalizer<UsageController> localizer) : Controller
{
    private readonly IStringLocalizer S = localizer;

    /// <summary>Zobrazí spotřebu podle filtru.</summary>
    /// <param name="filter">Filtr z adresy.</param>
    /// <returns>Stránka Spotřeba.</returns>
    public async Task<IActionResult> Index(UsageFilter filter)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var (from, to) = filter.ResolvePeriod(await usageStore.GetTodayAsync());
        var rows = await usageStore.GetAsync(from, to);

        return View(AIUsageReport.Build(
            rows,
            filter,
            from,
            to,
            GetModuleNames(),
            await GetConnectionNamesAsync(),
            new UsageReportLabels(S["Other"], S["Input tokens"], S["Output tokens"])));
    }

    /// <summary>Stáhne denní součty podle stejného filtru jako CSV.</summary>
    /// <param name="filter">Filtr z adresy.</param>
    /// <returns>Soubor CSV.</returns>
    public async Task<IActionResult> Export(UsageFilter filter)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var (from, to) = filter.ResolvePeriod(await usageStore.GetTodayAsync());
        var rows = await usageStore.GetAsync(from, to);

        string[] header =
        [
            S["Day"], S["Module"], S["Module ID"], S["Connection"], S["Model"], S["Type"], S["Processing"],
            S["Requests"], S["Requests without data"], S["Input tokens"], S["Output tokens"], S["Total tokens"],
        ];

        var csv = AIUsageReport.BuildCsv(
            rows,
            filter,
            GetModuleNames(),
            await GetConnectionNamesAsync(),
            header,
            type => type switch
            {
                AIModelType.Embedding => S["Embeddings"],
                AIModelType.Image => S["Images"],
                _ => S["Chat"],
            },
            isBatch => isBatch ? S["Batch"] : S["Real-time"],
            CultureInfo.CurrentCulture.TextInfo.ListSeparator);

        return File(csv, "text/csv; charset=utf-8", string.Create(CultureInfo.InvariantCulture, $"ai-usage-{from:yyyyMMdd}-{to:yyyyMMdd}.csv"));
    }

    private Func<string, string> GetModuleNames()
    {
        var names = extensionManager.GetExtensions()
            .GroupBy(e => e.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Manifest?.Name, StringComparer.Ordinal);

        return id => NameOrDefault(names, id);
    }

    private async Task<Func<string, string>> GetConnectionNamesAsync()
    {
        var names = (await connectionStore.GetConnectionsAsync())
            .ToDictionary(c => c.Name, c => (string?)c.DisplayName, StringComparer.Ordinal);

        return name => NameOrDefault(names, name);
    }

    private static string NameOrDefault(Dictionary<string, string?> names, string id)
        => names.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name) ? name : id;

    private Task<bool> CanManageAsync() => authorizationService.AuthorizeAsync(User, Permissions.ManageAIConnections);
}
