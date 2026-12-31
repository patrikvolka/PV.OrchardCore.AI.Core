using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using PV.OrchardCore.AI.Core.Providers;
using PV.OrchardCore.AI.Core.Services;
using PV.OrchardCore.AI.Core.Tasks;

namespace PV.OrchardCore.AI.Core;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IPermissionProvider, Permissions>();
        services.AddScoped<INavigationProvider, AdminMenu>();

        services.AddScoped<IAIConnectionStore, AIConnectionStore>();
        services.AddScoped<IAIModelCatalog, AIModelCatalog>();
        services.AddScoped<IAIClientFactory, AIClientFactory>();

        // Batch API: evidence dávek a úloha na pozadí, která doručuje výsledky handlerům modulů.
        services.AddScoped<IAIBatchManager, AIBatchManager>();
        services.AddSingleton<IBackgroundTask, AIBatchBackgroundTask>();

        // Handler testovacích dávek ze stránky Test v administraci.
        services.AddScoped<IAIBatchResultHandler, AITestBatchHandler>();

        // Poskytovatelé. Další se přidají jako další IAIProvider.
        services.AddSingleton<IAIProvider, OpenAICompatibleProvider>();
        services.AddSingleton<IAIProvider, AnthropicProvider>();
        services.AddSingleton<IAIProvider, GoogleProvider>();
    }
}
