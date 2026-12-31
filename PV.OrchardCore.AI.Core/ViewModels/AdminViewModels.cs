using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.ViewModels;

public sealed class ConnectionsIndexViewModel
{
    public List<ConnectionSummary> Connections { get; set; } = [];
}

public sealed record ConnectionSummary(
    string Name,
    string DisplayName,
    string ProviderDisplayName,
    string Endpoint,
    bool Enabled,
    int EnabledModels,
    int TotalModels,
    bool MissingSecret);

public sealed class EditConnectionViewModel
{
    public bool IsNew { get; set; }

    // Nullable záměrně: ASP.NET Core jinak bere ne-nullable řetězce jako povinné ([Required])
    // a odmítne prázdný endpoint (nativní poskytovatelé) i neodeslaný název při úpravě.
    public string? Name { get; set; }

    public string? DisplayName { get; set; }

    public string? ProviderName { get; set; }

    public string? Endpoint { get; set; }

    public AICredentialType CredentialType { get; set; } = AICredentialType.BearerToken;

    /// <summary>Nové tajemství. Prázdné = ponechat stávající.</summary>
    public string? Secret { get; set; }

    public bool ClearSecret { get; set; }

    public string? HeaderName { get; set; }

    public int TimeoutSeconds { get; set; } = 120;

    public bool Enabled { get; set; } = true;

    [BindNever]
    public bool HasSecret { get; set; }

    [BindNever]
    public List<SelectListItem> Providers { get; set; } = [];
}

public sealed class ModelsViewModel
{
    [BindNever]
    public string ConnectionName { get; set; } = string.Empty;

    [BindNever]
    public string ConnectionDisplayName { get; set; } = string.Empty;

    [BindNever]
    public string? DiscoveryError { get; set; }

    [BindNever]
    public int DiscoveredCount { get; set; }

    [BindNever]
    public bool SupportsEmbeddings { get; set; } = true;

    /// <summary>Poskytovatel připojení umí generátory obrázků (typ <see cref="AIModelType.Image"/>).</summary>
    [BindNever]
    public bool SupportsImages { get; set; }

    [BindNever]
    public bool SupportsBatch { get; set; }

    public List<ModelRowViewModel> Rows { get; set; } = [];

    /// <summary>Ruční přidání modelu, který endpoint nevypisuje.</summary>
    public string? NewModelName { get; set; }

    public AIModelType NewModelType { get; set; } = AIModelType.Chat;
}

public sealed class TestViewModel
{
    public string? ChatModelId { get; set; }

    public string? Prompt { get; set; } = "Describe Orchard Core in one sentence.";

    public string? EmbeddingModelId { get; set; }

    public string? EmbeddingText { get; set; } = "Orchard Core is a modular CMS for .NET.";

    public string? BatchChatModelId { get; set; }

    public string? BatchEmbeddingModelId { get; set; }

    [BindNever]
    public string? Output { get; set; }

    [BindNever]
    public string? OutputError { get; set; }

    [BindNever]
    public long? ElapsedMilliseconds { get; set; }

    [BindNever]
    public List<AIBatchJob> RecentBatches { get; set; } = [];

    [BindNever]
    public List<Services.AITestBatchResult> Results { get; set; } = [];
}

public sealed class BatchesIndexViewModel
{
    public List<BatchRowViewModel> Jobs { get; set; } = [];
}

public sealed record BatchRowViewModel(AIBatchJob Job, string ConnectionDisplayName);

public sealed class ModelRowViewModel
{
    /// <summary>ID položky katalogu; prázdné u modelu, který je zatím jen nalezený na endpointu.</summary>
    public string? Id { get; set; }

    public string ModelName { get; set; } = string.Empty;

    public string? DisplayName { get; set; }

    public bool Enabled { get; set; }

    public AIModelType Type { get; set; }

    public bool SupportsTools { get; set; }

    public bool SupportsVision { get; set; }

    public bool SupportsJson { get; set; }

    public bool SupportsBatch { get; set; }

    public int? ContextWindow { get; set; }

    /// <summary>Odebrat z katalogu (jen u nakonfigurovaných modelů).</summary>
    public bool Remove { get; set; }

    /// <summary>Endpoint model při posledním načtení nabízel.</summary>
    [BindNever]
    public bool Discovered { get; set; }
}
