using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace PV.OrchardCore.AI.Core;

public sealed class AdminMenu(IStringLocalizer<AdminMenu> localizer) : AdminNavigationProvider
{
    private readonly IStringLocalizer S = localizer;

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            // Klíč musí být „Settings“ jako v OrchardCore 3, jinak vznikne druhá skupina menu.
            .Add(S["Settings"], settings => settings
                .Add(S["Artificial Intelligence"], S["Artificial Intelligence"].PrefixPosition(), ai => ai
                    .Id("pv-ai")
                    .Add(S["Connections"], S["Connections"].PrefixPosition(), connections => connections
                        .Id("pv-ai-connections")
                        .Action("Index", "Admin", new { area = "PV.OrchardCore.AI.Core" })
                        .Permission(Permissions.ManageAIConnections)
                        .LocalNav())
                    .Add(S["Batches"], S["Batches"].PrefixPosition(), batches => batches
                        .Id("pv-ai-batches")
                        .Action("Index", "Batches", new { area = "PV.OrchardCore.AI.Core" })
                        .Permission(Permissions.ManageAIConnections)
                        .LocalNav())
                    .Add(S["Usage"], S["Usage"].PrefixPosition(), usage => usage
                        .Id("pv-ai-usage")
                        .Action("Index", "Usage", new { area = "PV.OrchardCore.AI.Core" })
                        .Permission(Permissions.ManageAIConnections)
                        .LocalNav())
                    .Add(S["Test"], S["Test"].PrefixPosition(), test => test
                        .Id("pv-ai-test")
                        .Action("Index", "Test", new { area = "PV.OrchardCore.AI.Core" })
                        .Permission(Permissions.ManageAIConnections)
                        .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
