using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;
using OrchardCore.Environment.Extensions;
using PV.OrchardCore.AI.Core.Services;
using PV.OrchardCore.AI.Core.ViewModels;

namespace PV.OrchardCore.AI.Core.Controllers;

/// <summary>
/// Statistika spotřeby tokenů podle modulů, modelů a dnů.
/// </summary>
[Admin]
public sealed class UsageController(
    IAIUsageStore usageStore,
    IAIConnectionStore connectionStore,
    IExtensionManager extensionManager,
    IAuthorizationService authorizationService) : Controller
{
    private const int DefaultDays = 30;

    // Delší období se vypisuje po měsících.
    private const int MaxDaysByDay = 90;

    /// <summary>Zobrazí spotřebu za posledních <paramref name="days"/> dní včetně dneška.</summary>
    /// <param name="days">Délka období; nepovolená hodnota se nahradí výchozí.</param>
    /// <returns>Stránka Spotřeba.</returns>
    public async Task<IActionResult> Index(int days = DefaultDays)
    {
        if (!await authorizationService.AuthorizeAsync(User, Permissions.ManageAIConnections))
        {
            return Forbid();
        }

        if (!UsageIndexViewModel.AllowedDays.Contains(days))
        {
            days = DefaultDays;
        }

        var to = await usageStore.GetTodayAsync();
        var from = to.AddDays(1 - days);
        var rows = await usageStore.GetAsync(from, to);

        var moduleNames = extensionManager.GetExtensions()
            .GroupBy(e => e.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Manifest?.Name, StringComparer.Ordinal);
        var connections = (await connectionStore.GetConnectionsAsync())
            .ToDictionary(c => c.Name, c => (string?)c.DisplayName, StringComparer.Ordinal);

        var byMonth = days > MaxDaysByDay;

        return View(new UsageIndexViewModel
        {
            Days = days,
            From = from,
            To = to,
            ByMonth = byMonth,
            Totals = UsageTotals.Sum(rows),
            Modules = rows
                .GroupBy(r => r.ModuleId, StringComparer.Ordinal)
                .Select(module => new ModuleUsageViewModel(
                    module.Key,
                    NameOrDefault(moduleNames, module.Key),
                    UsageTotals.Sum(module),
                    module
                        .GroupBy(r => (r.ConnectionName, r.ModelName, r.ModelType, r.IsBatch))
                        .Select(m => new ModelUsageViewModel(
                            m.Key.ModelName,
                            NameOrDefault(connections, m.Key.ConnectionName),
                            m.Key.ModelType,
                            m.Key.IsBatch,
                            UsageTotals.Sum(m)))
                        .OrderByDescending(m => m.Totals.TotalTokens)
                        .ThenByDescending(m => m.Totals.Requests)
                        .ToList()))
                .OrderByDescending(m => m.Totals.TotalTokens)
                .ThenByDescending(m => m.Totals.Requests)
                .ToList(),
            Periods = rows
                .GroupBy(r => byMonth ? r.Day[..7] : r.Day, StringComparer.Ordinal)
                .OrderByDescending(g => g.Key, StringComparer.Ordinal)
                .Select(g => new PeriodUsageViewModel(FormatPeriod(g.Key, byMonth), UsageTotals.Sum(g)))
                .ToList(),
        });
    }

    private static string NameOrDefault(Dictionary<string, string?> names, string id)
        => names.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name) ? name : id;

    private static string FormatPeriod(string key, bool byMonth) => byMonth
        ? DateOnly.ParseExact(key + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("Y", CultureInfo.CurrentCulture)
        : DateOnly.ParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d", CultureInfo.CurrentCulture);
}
