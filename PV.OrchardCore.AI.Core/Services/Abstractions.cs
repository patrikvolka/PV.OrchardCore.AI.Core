using Microsoft.Extensions.AI;
using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.Services;

/// <summary>
/// Povolený model, jak ho vidí ostatní moduly.
/// </summary>
/// <param name="Id">Stabilní ID položky katalogu – tuto hodnotu si modul ukládá do svého nastavení.</param>
public sealed record AIModelInfo(
    string Id,
    string ConnectionName,
    string ConnectionDisplayName,
    string ModelName,
    string DisplayName,
    AIModelType Type,
    AICapabilities Capabilities,
    int? ContextWindow);

/// <summary>
/// Připojení spolu s dešifrovaným tajemstvím. Předává se jen poskytovateli, nikam se neukládá.
/// </summary>
public sealed record AIConnectionContext(AIConnection Connection, string? Secret);

/// <summary>
/// Poskytovatel umí z připojení vytvořit klienty <c>Microsoft.Extensions.AI</c> a vypsat dostupné modely.
/// Další poskytovatele (nativní Anthropic, Google…) stačí zaregistrovat jako další implementaci.
/// </summary>
public interface IAIProvider
{
    /// <summary>Technický název ukládaný v <see cref="AIConnection.ProviderName"/>.</summary>
    string Name { get; }

    string DisplayName { get; }

    /// <summary>URL použitá při prázdném endpointu připojení. <c>null</c> = endpoint je povinný.</summary>
    string? DefaultEndpoint { get; }

    /// <summary>Poskytovatel umí embeddingy. Jinak u jeho připojení nelze povolit embeddingový model.</summary>
    bool SupportsEmbeddings { get; }

    /// <summary>Poskytovatel vyžaduje API klíč (přihlášení „Žádné“ nelze zvolit).</summary>
    bool RequiresApiKey { get; }

    IChatClient CreateChatClient(AIConnectionContext connection, string modelName);

    IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AIConnectionContext connection, string modelName);

    /// <summary>Vrátí ID modelů, které endpoint nabízí. Slouží zároveň jako test připojení.</summary>
    Task<IReadOnlyList<string>> ListModelsAsync(AIConnectionContext connection, CancellationToken cancellationToken);
}

/// <summary>
/// Volitelné rozšíření poskytovatele o generování obrázků (modely typu <see cref="AIModelType.Image"/>).
/// Poskytovatel bez tohoto rozhraní obrázkové modely v katalogu nenabízí.
/// </summary>
/// <remarks><c>IImageGenerator</c> je v <c>Microsoft.Extensions.AI</c> experimentální (diagnostika MEAI001).</remarks>
public interface IAIImageGenerationProvider
{
    /// <summary>Vytvoří generátor obrázků pro model připojení.</summary>
    /// <param name="connection">Připojení s dešifrovaným tajemstvím.</param>
    /// <param name="modelName">ID modelu u poskytovatele (např. <c>gpt-image-1</c>, <c>imagen-4.0-generate-001</c>).</param>
    /// <returns>Generátor obrázků; volající ho po použití uvolní.</returns>
    IImageGenerator CreateImageGenerator(AIConnectionContext connection, string modelName);
}

/// <summary>
/// Úložiště připojení (nastavení webu). Tajemství šifruje přes <c>IDataProtector</c>.
/// </summary>
public interface IAIConnectionStore
{
    /// <summary>Připojení pro čtení (sdílená cache nastavení – neměnit).</summary>
    Task<IReadOnlyList<AIConnection>> GetConnectionsAsync();

    /// <summary>Připojení pro úpravu (vlastní kopie, kterou lze změnit a uložit přes <see cref="SaveConnectionAsync"/>).</summary>
    Task<AIConnection?> LoadConnectionForUpdateAsync(string name);

    Task SaveConnectionAsync(AIConnection connection);

    Task<bool> DeleteConnectionAsync(string name);

    string ProtectSecret(string secret);

    /// <summary>Dešifruje tajemství. Vrátí <c>null</c>, když chybí nebo ho nelze dešifrovat (např. po přenosu na jiný server).</summary>
    string? UnprotectSecret(AIConnection connection);
}

/// <summary>
/// Katalog povolených modelů. Moduly z něj nabízejí výběr ve svém nastavení.
/// </summary>
public interface IAIModelCatalog
{
    /// <summary>Povolené modely daného typu, které mají všechny požadované schopnosti.</summary>
    Task<IReadOnlyList<AIModelInfo>> GetEnabledModelsAsync(AIModelType type, AICapabilities required = AICapabilities.None);

    /// <summary>Najde povolený model podle ID. Vrátí <c>null</c>, pokud neexistuje nebo je zakázaný (sám nebo jeho připojení).</summary>
    Task<AIModelInfo?> FindModelAsync(string modelId);
}

/// <summary>
/// Vytváří klienty pro modely z katalogu. Klienta po použití uvolněte (<c>using</c>).
/// </summary>
/// <remarks>
/// Spotřeba tokenů se připisuje modulu, ze kterého se metoda volá (podle názvu sestavení). Když model volá
/// sdílená knihovna za jiný modul, použijte přetížení s ID modulu.
/// </remarks>
public interface IAIClientFactory
{
    /// <exception cref="AIModelNotAvailableException">Model není v katalogu povolený nebo nejde použít.</exception>
    Task<IChatClient> GetChatClientAsync(string modelId);

    /// <exception cref="AIModelNotAvailableException">Model není v katalogu povolený nebo nejde použít.</exception>
    Task<IEmbeddingGenerator<string, Embedding<float>>> GetEmbeddingGeneratorAsync(string modelId);

    /// <summary>Vytvoří generátor obrázků pro model typu <see cref="AIModelType.Image"/>.</summary>
    /// <param name="modelId">Stabilní ID položky katalogu.</param>
    /// <returns>Generátor obrázků; po použití ho uvolněte.</returns>
    /// <exception cref="AIModelNotAvailableException">Model není v katalogu povolený, není obrázkový nebo ho poskytovatel neumí.</exception>
    Task<IImageGenerator> GetImageGeneratorAsync(string modelId);

    /// <summary>Vytvoří chatového klienta a spotřebu připíše zadanému modulu.</summary>
    /// <param name="modelId">Stabilní ID položky katalogu.</param>
    /// <param name="moduleId">ID modulu, kterému se spotřeba připíše.</param>
    /// <returns>Chatový klient; po použití ho uvolněte.</returns>
    /// <exception cref="AIModelNotAvailableException">Model není v katalogu povolený nebo nejde použít.</exception>
    Task<IChatClient> GetChatClientAsync(string modelId, string moduleId) => GetChatClientAsync(modelId);

    /// <summary>Vytvoří generátor embeddingů a spotřebu připíše zadanému modulu.</summary>
    /// <param name="modelId">Stabilní ID položky katalogu.</param>
    /// <param name="moduleId">ID modulu, kterému se spotřeba připíše.</param>
    /// <returns>Generátor embeddingů; po použití ho uvolněte.</returns>
    /// <exception cref="AIModelNotAvailableException">Model není v katalogu povolený nebo nejde použít.</exception>
    Task<IEmbeddingGenerator<string, Embedding<float>>> GetEmbeddingGeneratorAsync(string modelId, string moduleId) => GetEmbeddingGeneratorAsync(modelId);

    /// <summary>Vytvoří generátor obrázků a spotřebu připíše zadanému modulu.</summary>
    /// <param name="modelId">Stabilní ID položky katalogu.</param>
    /// <param name="moduleId">ID modulu, kterému se spotřeba připíše.</param>
    /// <returns>Generátor obrázků; po použití ho uvolněte.</returns>
    /// <exception cref="AIModelNotAvailableException">Model není v katalogu povolený, není obrázkový nebo ho poskytovatel neumí.</exception>
    Task<IImageGenerator> GetImageGeneratorAsync(string modelId, string moduleId) => GetImageGeneratorAsync(modelId);
}

/// <summary>
/// Model vybraný v modulu není dostupný (zakázán, smazán, chybí klíč…). Modul má AI funkci skrýt
/// nebo zobrazit „AI není nakonfigurováno“, ne spadnout.
/// </summary>
public sealed class AIModelNotAvailableException(string modelId, string reason)
    : InvalidOperationException($"AI model '{modelId}' is not available: {reason}")
{
    public string ModelId { get; } = modelId;

    public string Reason { get; } = reason;
}
