using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using PV.OrchardCore.AI.Core.Models;
using PV.OrchardCore.AI.Core.Services;
using PV.OrchardCore.AI.Core.ViewModels;

namespace PV.OrchardCore.AI.Core.Controllers;

[Admin]
public sealed partial class AdminController(
    IAIConnectionStore store,
    IEnumerable<IAIProvider> providers,
    IAuthorizationService authorizationService,
    INotifier notifier,
    IHtmlLocalizer<AdminController> htmlLocalizer,
    IStringLocalizer<AdminController> stringLocalizer,
    ILogger<AdminController> logger) : Controller
{
    private const int MinTimeoutSeconds = 5;
    private const int MaxTimeoutSeconds = 600;
    private const int DiscoveryTimeoutSeconds = 30;

    private readonly IHtmlLocalizer H = htmlLocalizer;
    private readonly IStringLocalizer S = stringLocalizer;

    public async Task<IActionResult> Index()
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var connections = await store.GetConnectionsAsync();

        var model = new ConnectionsIndexViewModel
        {
            Connections = connections.Select(c => new ConnectionSummary(
                c.Name,
                string.IsNullOrWhiteSpace(c.DisplayName) ? c.Name : c.DisplayName,
                GetProvider(c.ProviderName) is { } provider ? S[provider.DisplayName] : c.ProviderName,
                string.IsNullOrWhiteSpace(c.Endpoint) ? GetProvider(c.ProviderName)?.DefaultEndpoint ?? string.Empty : c.Endpoint,
                c.Enabled,
                c.Models.Count(m => m.Enabled),
                c.Models.Count,
                c.CredentialType != AICredentialType.None && store.UnprotectSecret(c) is null)).ToList(),
        };

        return View(model);
    }

    public async Task<IActionResult> Create()
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var model = new EditConnectionViewModel
        {
            IsNew = true,
            ProviderName = providers.FirstOrDefault()?.Name ?? string.Empty,
        };

        PopulateProviders(model);

        return View("Edit", model);
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePost(EditConnectionViewModel model)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        model.IsNew = true;
        model.Name = model.Name?.Trim().ToLowerInvariant() ?? string.Empty;

        var existing = await store.GetConnectionsAsync();
        Validate(model, existing.Any(c => c.Name == model.Name));

        if (!ModelState.IsValid)
        {
            PopulateProviders(model);
            return View("Edit", model);
        }

        var connection = new AIConnection { Name = model.Name };
        Apply(model, connection);

        await store.SaveConnectionAsync(connection);
        await notifier.SuccessAsync(H["The connection has been created. Now enable the models that modules may use."]);

        return RedirectToAction(nameof(Models), new { name = connection.Name });
    }

    public async Task<IActionResult> Edit(string name)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var connection = await store.LoadConnectionForUpdateAsync(name);
        if (connection is null)
        {
            return NotFound();
        }

        var model = new EditConnectionViewModel
        {
            Name = connection.Name,
            DisplayName = connection.DisplayName,
            ProviderName = connection.ProviderName,
            Endpoint = connection.Endpoint,
            CredentialType = connection.CredentialType,
            HeaderName = connection.HeaderName,
            TimeoutSeconds = connection.TimeoutSeconds,
            Enabled = connection.Enabled,
            HasSecret = !string.IsNullOrEmpty(connection.ProtectedSecret),
        };

        PopulateProviders(model);

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPost(string name, EditConnectionViewModel model)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var connection = await store.LoadConnectionForUpdateAsync(name);
        if (connection is null)
        {
            return NotFound();
        }

        model.IsNew = false;
        model.Name = connection.Name;
        model.HasSecret = !string.IsNullOrEmpty(connection.ProtectedSecret) && !model.ClearSecret;

        Validate(model, nameTaken: false);

        if (!ModelState.IsValid)
        {
            PopulateProviders(model);
            return View(model);
        }

        Apply(model, connection);

        await store.SaveConnectionAsync(connection);
        await notifier.SuccessAsync(H["The connection has been saved."]);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string name)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        if (await store.DeleteConnectionAsync(name))
        {
            await notifier.SuccessAsync(H["The connection has been deleted."]);
        }

        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Models(string name)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var connection = await store.LoadConnectionForUpdateAsync(name);
        if (connection is null)
        {
            return NotFound();
        }

        var connectionProvider = GetProvider(connection.ProviderName);
        var supportsEmbeddings = connectionProvider?.SupportsEmbeddings ?? true;
        var supportsImages = connectionProvider is IAIImageGenerationProvider;

        var model = new ModelsViewModel
        {
            ConnectionName = connection.Name,
            ConnectionDisplayName = string.IsNullOrWhiteSpace(connection.DisplayName) ? connection.Name : connection.DisplayName,
            SupportsEmbeddings = supportsEmbeddings,
            SupportsImages = supportsImages,
            SupportsBatch = connectionProvider is IAIBatchProvider,
        };

        var discovered = await DiscoverModelsAsync(connection, model);
        var discoveredSet = discovered.ToHashSet(StringComparer.Ordinal);

        model.Rows.AddRange(connection.Models.Select(m => new ModelRowViewModel
        {
            Id = m.Id,
            ModelName = m.ModelName,
            DisplayName = m.DisplayName,
            Enabled = m.Enabled,
            Type = m.Type,
            SupportsTools = m.Capabilities.HasFlag(AICapabilities.Tools),
            SupportsVision = m.Capabilities.HasFlag(AICapabilities.Vision),
            SupportsJson = m.Capabilities.HasFlag(AICapabilities.JsonOutput),
            SupportsBatch = m.Capabilities.HasFlag(AICapabilities.Batch),
            ContextWindow = m.ContextWindow,
            Discovered = discoveredSet.Contains(m.ModelName),
        }));

        var configured = connection.Models.Select(m => m.ModelName).ToHashSet(StringComparer.Ordinal);

        model.Rows.AddRange(discovered
            .Where(id => !configured.Contains(id))
            .Select(id => new ModelRowViewModel
            {
                ModelName = id,
                Type = GuessModelType(id, supportsEmbeddings, supportsImages),
                Discovered = true,
            }));

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Models))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ModelsPost(string name, ModelsViewModel model)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var connection = await store.LoadConnectionForUpdateAsync(name);
        if (connection is null)
        {
            return NotFound();
        }

        var existing = connection.Models.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var result = new List<AIModelEntry>();

        var connectionProvider = GetProvider(connection.ProviderName);

        // Typ, který poskytovatel neumí (embeddingy u Anthropicu, obrázky bez IAIImageGenerationProvider),
        // vynutit na Chat, aby se nedal povolit nefunkční model.
        var supportsEmbeddings = connectionProvider is not { SupportsEmbeddings: false };
        var supportsImages = connectionProvider is IAIImageGenerationProvider;
        model.Rows.ForEach(r => r.Type = SupportedType(r.Type, supportsEmbeddings, supportsImages));
        model.NewModelType = SupportedType(model.NewModelType, supportsEmbeddings, supportsImages);

        // Dávky jen u poskytovatelů s Batch API; u embeddingových modelů jen když poskytovatel umí embeddingové dávky.
        // Obrázkové modely dávky nemají.
        model.Rows.ForEach(r => r.SupportsBatch &= connectionProvider is IAIBatchProvider batchProvider &&
            (r.Type == AIModelType.Chat || (r.Type == AIModelType.Embedding && batchProvider.SupportsEmbeddingBatches)));

        foreach (var row in model.Rows)
        {
            if (!string.IsNullOrEmpty(row.Id))
            {
                if (!existing.TryGetValue(row.Id, out var entry) || row.Remove)
                {
                    continue;
                }

                ApplyRow(row, entry);
                result.Add(entry);
            }
            else if (row.Enabled && !string.IsNullOrWhiteSpace(row.ModelName))
            {
                var entry = new AIModelEntry { Id = NewId(), ModelName = row.ModelName.Trim() };
                ApplyRow(row, entry);
                result.Add(entry);
            }
        }

        // Modely, které formulář neobsahoval (např. souběžná úprava), nezahazovat.
        var posted = model.Rows.Where(r => !string.IsNullOrEmpty(r.Id)).Select(r => r.Id!).ToHashSet(StringComparer.Ordinal);
        result.AddRange(connection.Models.Where(m => !posted.Contains(m.Id)));

        if (!string.IsNullOrWhiteSpace(model.NewModelName))
        {
            var newName = model.NewModelName.Trim();
            if (!result.Any(m => m.ModelName == newName && m.Type == model.NewModelType))
            {
                result.Add(new AIModelEntry
                {
                    Id = NewId(),
                    ModelName = newName,
                    Type = model.NewModelType,
                    Enabled = true,
                });
            }
        }

        connection.Models = result;

        await store.SaveConnectionAsync(connection);
        await notifier.SuccessAsync(H["The models have been saved."]);

        return RedirectToAction(nameof(Models), new { name });
    }

    private async Task<IReadOnlyList<string>> DiscoverModelsAsync(AIConnection connection, ModelsViewModel model)
    {
        var provider = GetProvider(connection.ProviderName);
        if (provider is null)
        {
            model.DiscoveryError = S["The provider '{0}' is not available.", connection.ProviderName];
            return [];
        }

        var secret = store.UnprotectSecret(connection);
        if (connection.CredentialType != AICredentialType.None && secret is null)
        {
            model.DiscoveryError = S["The connection has no usable credentials. Enter the key again in the connection settings."];
            return [];
        }

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Min(connection.TimeoutSeconds, DiscoveryTimeoutSeconds)));
            var models = await provider.ListModelsAsync(new AIConnectionContext(connection, secret), cts.Token);
            model.DiscoveredCount = models.Count;

            return models;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Loading models from the AI connection {Connection} failed.", connection.Name);
            model.DiscoveryError = S["The models could not be loaded from the endpoint: {0}", ex.Message];

            return [];
        }
    }

    private void Validate(EditConnectionViewModel model, bool nameTaken)
    {
        if (model.IsNew)
        {
            if (string.IsNullOrWhiteSpace(model.Name) || !NameRegex().IsMatch(model.Name))
            {
                ModelState.AddModelError(nameof(model.Name), S["The technical name may contain only lowercase letters, digits, '-' and '_' (max. 50 characters)."]);
            }
            else if (nameTaken)
            {
                ModelState.AddModelError(nameof(model.Name), S["A connection with this name already exists."]);
            }
        }

        if (string.IsNullOrWhiteSpace(model.DisplayName))
        {
            ModelState.AddModelError(nameof(model.DisplayName), S["The display name is required."]);
        }

        var provider = GetProvider(model.ProviderName);
        if (provider is null)
        {
            ModelState.AddModelError(nameof(model.ProviderName), S["Select a provider."]);
        }

        var endpointOptional = provider?.DefaultEndpoint is not null && string.IsNullOrWhiteSpace(model.Endpoint);
        if (!endpointOptional &&
            (!Uri.TryCreate(model.Endpoint?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
        {
            ModelState.AddModelError(nameof(model.Endpoint), S["Enter an absolute http(s) URL."]);
        }

        if (provider is { RequiresApiKey: true } && model.CredentialType == AICredentialType.None)
        {
            ModelState.AddModelError(nameof(model.CredentialType), S["This provider requires an API key."]);
        }

        if (model.CredentialType == AICredentialType.CustomHeader &&
            (string.IsNullOrWhiteSpace(model.HeaderName) || !HeaderNameRegex().IsMatch(model.HeaderName.Trim())))
        {
            ModelState.AddModelError(nameof(model.HeaderName), S["Enter a valid header name (letters, digits and '-')."]);
        }

        var willHaveSecret = !string.IsNullOrWhiteSpace(model.Secret) || (model.HasSecret && !model.ClearSecret);
        if (model.CredentialType != AICredentialType.None && !willHaveSecret)
        {
            ModelState.AddModelError(nameof(model.Secret), S["Enter the key or token."]);
        }

        if (model.TimeoutSeconds is < MinTimeoutSeconds or > MaxTimeoutSeconds)
        {
            ModelState.AddModelError(nameof(model.TimeoutSeconds), S["The timeout must be between {0} and {1} seconds.", MinTimeoutSeconds, MaxTimeoutSeconds]);
        }
    }

    private void Apply(EditConnectionViewModel model, AIConnection connection)
    {
        connection.DisplayName = model.DisplayName?.Trim() ?? string.Empty;
        connection.ProviderName = model.ProviderName ?? string.Empty;
        connection.Endpoint = model.Endpoint?.Trim() ?? string.Empty;
        connection.CredentialType = model.CredentialType;
        connection.HeaderName = model.CredentialType == AICredentialType.CustomHeader ? model.HeaderName?.Trim() : null;
        connection.TimeoutSeconds = model.TimeoutSeconds;
        connection.Enabled = model.Enabled;

        if (model.CredentialType == AICredentialType.None || model.ClearSecret)
        {
            connection.ProtectedSecret = null;
        }

        if (model.CredentialType != AICredentialType.None && !string.IsNullOrWhiteSpace(model.Secret))
        {
            connection.ProtectedSecret = store.ProtectSecret(model.Secret.Trim());
        }
    }

    private static void ApplyRow(ModelRowViewModel row, AIModelEntry entry)
    {
        entry.DisplayName = string.IsNullOrWhiteSpace(row.DisplayName) ? null : row.DisplayName.Trim();
        entry.Enabled = row.Enabled;
        entry.Type = row.Type;
        entry.ContextWindow = row.ContextWindow is > 0 ? row.ContextWindow : null;
        entry.Capabilities =
            (row.SupportsTools ? AICapabilities.Tools : AICapabilities.None) |
            (row.SupportsVision ? AICapabilities.Vision : AICapabilities.None) |
            (row.SupportsJson ? AICapabilities.JsonOutput : AICapabilities.None) |
            (row.SupportsBatch ? AICapabilities.Batch : AICapabilities.None);
    }

    private void PopulateProviders(EditConnectionViewModel model)
    {
        model.Providers = providers
            .Select(p => new SelectListItem(S[p.DisplayName], p.Name, p.Name == model.ProviderName))
            .ToList();
    }

    private IAIProvider? GetProvider(string? name) => providers.FirstOrDefault(p => p.Name == name);

    private Task<bool> CanManageAsync() => authorizationService.AuthorizeAsync(User, Permissions.ManageAIConnections);

    /// <summary>
    /// Odhad typu nově nalezeného modelu podle názvu. Gemini „…-image“ zůstává Chat (obrázky vrací v odpovědi chatu),
    /// jako generátor obrázků se odhadují jen Imagen, DALL·E a gpt-image.
    /// </summary>
    private static AIModelType GuessModelType(string modelName, bool supportsEmbeddings, bool supportsImages)
    {
        if (supportsEmbeddings && modelName.Contains("embed", StringComparison.OrdinalIgnoreCase))
        {
            return AIModelType.Embedding;
        }

        if (supportsImages && (modelName.Contains("imagen", StringComparison.OrdinalIgnoreCase) ||
                               modelName.Contains("dall-e", StringComparison.OrdinalIgnoreCase) ||
                               modelName.Contains("gpt-image", StringComparison.OrdinalIgnoreCase)))
        {
            return AIModelType.Image;
        }

        return AIModelType.Chat;
    }

    /// <summary>Vrátí typ, pokud ho poskytovatel umí, jinak <see cref="AIModelType.Chat"/>.</summary>
    private static AIModelType SupportedType(AIModelType type, bool supportsEmbeddings, bool supportsImages) => type switch
    {
        AIModelType.Embedding when !supportsEmbeddings => AIModelType.Chat,
        AIModelType.Image when !supportsImages => AIModelType.Chat,
        _ => type,
    };

    private static string NewId() => Guid.NewGuid().ToString("n");

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,49}$")]
    private static partial Regex NameRegex();

    [GeneratedRegex("^[A-Za-z0-9-]{1,100}$")]
    private static partial Regex HeaderNameRegex();
}
