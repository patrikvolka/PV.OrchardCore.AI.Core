namespace PV.OrchardCore.AI.Core.Models;

/// <summary>
/// Jak se připojení prokazuje vůči API.
/// </summary>
public enum AICredentialType
{
    /// <summary>Bez přihlášení (typicky lokální Ollama, LM Studio).</summary>
    None = 0,

    /// <summary>API klíč / token v hlavičce <c>Authorization: Bearer …</c> (OpenAI, LiteLLM, vLLM).</summary>
    BearerToken = 1,

    /// <summary>Hodnota ve vlastní hlavičce, např. <c>api-key</c> (Azure OpenAI, některé proxy).</summary>
    CustomHeader = 2,
}

/// <summary>
/// Druh modelu. Moduly filtrují katalog podle toho, co potřebují.
/// </summary>
public enum AIModelType
{
    /// <summary>Chatový (textový, případně multimodální) model – <c>IChatClient</c>.</summary>
    Chat = 0,

    /// <summary>Embeddingový model – <c>IEmbeddingGenerator</c>.</summary>
    Embedding = 1,

    /// <summary>
    /// Generátor obrázků (OpenAI DALL·E / gpt-image, Google Imagen) – <c>IImageGenerator</c>.
    /// Jen u poskytovatelů s <see cref="Services.IAIImageGenerationProvider"/>.
    /// </summary>
    Image = 2,
}

/// <summary>
/// Schopnosti modelu, které správce u modelu potvrdil. Moduly je mohou vyžadovat.
/// </summary>
[Flags]
public enum AICapabilities
{
    None = 0,

    /// <summary>Volání nástrojů (function calling).</summary>
    Tools = 1,

    /// <summary>Vstup obrázků.</summary>
    Vision = 2,

    /// <summary>Strukturovaný výstup (JSON schema / JSON mode).</summary>
    JsonOutput = 4,

    /// <summary>Asynchronní dávkové zpracování (Batch API). Jen u poskytovatelů, kteří ho podporují.</summary>
    Batch = 8,
}

/// <summary>
/// Připojení k jednomu AI endpointu (cloud, LiteLLM proxy, lokální server).
/// </summary>
public sealed class AIConnection
{
    /// <summary>Technický název, unikátní v rámci tenanta. Po vytvoření se nemění.</summary>
    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Název poskytovatele (<see cref="Services.IAIProvider.Name"/>).</summary>
    public string ProviderName { get; set; } = string.Empty;

    /// <summary>Základní URL API, např. <c>http://localhost:4000</c> nebo <c>http://localhost:11434/v1</c>.</summary>
    public string Endpoint { get; set; } = string.Empty;

    public AICredentialType CredentialType { get; set; }

    /// <summary>Zašifrovaný klíč / token (<c>IDataProtector</c>). Nikdy se neukládá v otevřené podobě.</summary>
    public string? ProtectedSecret { get; set; }

    /// <summary>Název hlavičky pro <see cref="AICredentialType.CustomHeader"/>.</summary>
    public string? HeaderName { get; set; }

    public int TimeoutSeconds { get; set; } = 120;

    public bool Enabled { get; set; } = true;

    public List<AIModelEntry> Models { get; set; } = [];
}

/// <summary>
/// Model povolený (nebo dříve povolený) u připojení. Moduly si ukládají jeho <see cref="Id"/>.
/// </summary>
public sealed class AIModelEntry
{
    /// <summary>Stabilní ID položky katalogu. Nemění se ani při úpravě modelu, aby odkazy z modulů zůstaly platné.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>ID modelu u poskytovatele (např. <c>gpt-4.1-mini</c>, <c>qwen3:8b</c>).</summary>
    public string ModelName { get; set; } = string.Empty;

    public string? DisplayName { get; set; }

    public AIModelType Type { get; set; }

    public AICapabilities Capabilities { get; set; }

    public int? ContextWindow { get; set; }

    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Sekce nastavení webu s připojeními.
/// </summary>
public sealed class AISettings
{
    public List<AIConnection> Connections { get; set; } = [];
}
