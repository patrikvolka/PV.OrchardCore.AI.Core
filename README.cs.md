# PV AI Core pro Orchard Core

[English](README.md) · **Čeština**

[![Verze na NuGetu](https://img.shields.io/nuget/v/PatrikVolka.OrchardCore.AI.Core?label=NuGet)](https://www.nuget.org/packages/PatrikVolka.OrchardCore.AI.Core)
[![Stažení z NuGetu](https://img.shields.io/nuget/dt/PatrikVolka.OrchardCore.AI.Core?label=NuGet%20downloads)](https://www.nuget.org/packages/PatrikVolka.OrchardCore.AI.Core)
[![Licence: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

**Balíček NuGet:** [`PatrikVolka.OrchardCore.AI.Core`](https://www.nuget.org/packages/PatrikVolka.OrchardCore.AI.Core)

`PV.OrchardCore.AI.Core` a `PatrikVolka.OrchardCore.AI.Core` je stejný modul: první je název projektu a ID funkce v Orchard Core, druhý ID balíčku na nuget.org, kde je předpona `PV.` rezervovaná. Modul je zdarma pod licencí MIT a nepotřebuje licenční klíč.

Modul pro [Orchard Core](https://orchardcore.net) 3.0.2 (.NET 10) pro správu připojení k AI poskytovatelům a katalog povolených modelů. Ostatní moduly AI nevolají napřímo: nabízejí jen modely povolené tady a klienta si nechají vytvořit přes `IAIClientFactory`.

Návod pro administrátory je v [NAVOD.md](NAVOD.md).

## Co je vyzkoušené

| Oblast | Stav |
| --- | --- |
| Google: chat, embeddingy, chatové i embeddingové dávky | ověřeno proti skutečnému API |
| OpenAI-kompatibilní: chat, embeddingy | ověřeno proti Gemini v režimu kompatibility s OpenAI |
| Anthropic | **experimentální**, proti skutečnému API zatím neověřeno |
| Dávky ve formátu OpenAI (`/files` + `/batches`) | **experimentální**, proti skutečnému API zatím neověřeno |
| Generování obrázků (Imagen, DALL·E, gpt-image) | **experimentální**, proti skutečnému API zatím neověřeno |

Zkušenosti prosím hlaste v [Issues](https://github.com/patrikvolka/PV.OrchardCore.AI.Core/issues).

## Instalace

Balíček přidejte přímo do **webového projektu** Orchard Core, i když na něm závisí jiný modul. Orchard Core zaregistruje jen modul, na který webový projekt odkazuje přímo:

```shell
dotnet add package PatrikVolka.OrchardCore.AI.Core
```

Při použití zdrojového kódu odkažte z webového projektu na `PV.OrchardCore.AI.Core/PV.OrchardCore.AI.Core.csproj`. Potom zapněte funkci **AI Core** v **Nástroje → Funkce**.

## Koncept

- **Připojení:** endpoint, poskytovatel, přihlášení (žádné / Bearer token / vlastní hlavička) a časový limit. Klíče jsou šifrované přes ASP.NET Core Data Protection (oddělené pro každý tenant).
- **Katalog modelů:** u každého připojení správce povolí modely a potvrdí jejich typ (chat / embeddingy / generování obrázků) a schopnosti (nástroje, obrázky na vstupu, JSON výstup).
- **Moduly** si ve svém nastavení vyberou model z katalogu a uloží si jen jeho stabilní ID.

Administrace: **Nastavení → Umělá inteligence → Připojení**. Oprávnění: `ManageAIConnections` (ve výchozím stavu jen Administrator).

## Poskytovatelé

| Poskytovatel | Knihovna | Endpointy | Embeddingy | Generování obrázků |
| --- | --- | --- | --- | --- |
| `OpenAICompatible` | `Microsoft.Extensions.AI.OpenAI` | OpenAI, LiteLLM, Ollama (`/v1`), LM Studio, vLLM, llama.cpp server, LocalAI a další API kompatibilní s OpenAI | ano | ano, `/images/generations` (DALL·E, gpt-image) |
| `Anthropic` | oficiální SDK `Anthropic` | `https://api.anthropic.com` (výchozí, URL lze nechat prázdnou) | ne | ne |
| `Google` | oficiální SDK `Google.GenAI` | Gemini Developer API `https://generativelanguage.googleapis.com` (výchozí) | ano | ano, Imagen (`models.generateImages`) |

Nativní poskytovatelé vyžadují API klíč. U Anthropicu nejde povolit embeddingový model (Anthropic embeddingy nenabízí). Chatový klient Anthropicu má výchozí limit výstupu 16 000 tokenů; modul ho může změnit přes `ChatOptions.MaxOutputTokens`.

Další poskytovatel = další implementace `IAIProvider` zaregistrovaná v DI. Generování obrázků přidává volitelné rozhraní `IAIImageGenerationProvider` (u poskytovatele bez něj typ **Generování obrázků** v katalogu nejde zvolit).

Modely Gemini „…-image“ (např. `gemini-2.5-flash-image`) generují obrázky přes generateContent, v katalogu jsou proto typ **Chat** a obrázek vracejí v odpovědi chatu jako `DataContent`. Typ **Generování obrázků** je pro samostatné generátory (Imagen, DALL·E, gpt-image). Při načtení modelů z endpointu se typ odhaduje podle názvu (`imagen`, `dall-e`, `gpt-image`).

Příklady URL: OpenAI `https://api.openai.com/v1`, LiteLLM `http://localhost:4000`, Ollama `http://localhost:11434/v1`, LM Studio `http://localhost:1234/v1`.

## Použití v modulu

1. Odkaz na balíček (nebo projekt) a závislost v manifestu:
   ```csharp
   Dependencies = new[] { "PV.OrchardCore.AI.Core" }
   ```
2. Výběr modelu v nastavení modulu (nabízí jen povolené modely daného typu a schopností):
   ```cshtml
   @addTagHelper *, PV.OrchardCore.AI.Core

   <ai-model-picker asp-for="ChatModelId" model-type="Chat" capabilities="Tools" />
   ```
   Atributy: `model-type` (`Chat` / `Embedding` / `Image`), `capabilities` (`Tools`, `Vision`, `JsonOutput`, kombinace `"Tools, Vision"`), `allow-empty` (výchozí `true`).
   Pro vlastní UI je k dispozici `IAIModelCatalog.GetEnabledModelsAsync(type, capabilities)`.
3. Volání modelu (typy z `Microsoft.Extensions.AI`):
   ```csharp
   try
   {
       using var client = await aiClientFactory.GetChatClientAsync(settings.ChatModelId);
       var response = await client.GetResponseAsync(prompt);
       return response.Text;
   }
   catch (AIModelNotAvailableException)
   {
       // Model byl zakázán nebo smazán: AI funkci skrýt / zobrazit „AI není nakonfigurováno“.
   }
   ```
   Pro zobrazení AI funkcí jen při nakonfigurovaném modelu: `await aiModelCatalog.FindModelAsync(id) is not null`.
4. Generování obrázků (model typu `Image`). `IImageGenerator` je v `Microsoft.Extensions.AI` experimentální, modul proto
   potřebuje v csproj `<NoWarn>$(NoWarn);MEAI001</NoWarn>`:

   ```csharp
   using var generator = await aiClientFactory.GetImageGeneratorAsync(settings.ImageModelId);
   var response = await generator.GenerateImagesAsync(prompt, new ImageGenerationOptions { Count = 1 });

   // gpt-image a Imagen vracejí data (DataContent), DALL·E ve výchozím stavu dočasnou URL (UriContent).
   var image = response.Contents.OfType<DataContent>().FirstOrDefault();
   ```
   `ResponseFormat` nenastavujte obecně: gpt-image parametr `response_format` odmítá.

## Dávkové zpracování (Batch API)

Pro velké objemy, kde nevadí čekání (překlady, generování popisů, hromadná klasifikace, embedding dokumentů pro vyhledávání). Poskytovatelé dávky účtují obvykle za poloviční cenu a výsledky vracejí do 24 hodin.

| Poskytovatel | Chatové dávky | Embeddingové dávky | Jak |
| --- | --- | --- | --- |
| `Anthropic` | ano | ne (Anthropic embeddingy nemá) | Message Batches API |
| `Google` | ano | ano | Gemini Batch API, inline požadavky (celkem do cca 20 MB) |
| `OpenAICompatible` | ano | ano | soubor JSONL přes `/files` + `/batches` (OpenAI, Azure OpenAI, LiteLLM); lokální servery jako Ollama nebo LM Studio Batch API obvykle nemají |

Model musí mít v katalogu zapnutou schopnost **Dávky** (nabízí se jen u poskytovatelů s Batch API). Výběr modelu v modulu:

```cshtml
<ai-model-picker asp-for="BatchModelId" capabilities="Batch" />
<ai-model-picker asp-for="EmbeddingBatchModelId" model-type="Embedding" capabilities="Batch" />
```

Výsledky embeddingových dávek Gemini se čtou přímo z REST API (`GET /v1beta/batches/…`), protože `Google.GenAI` 2.2.0 je načte jako odpovědi chatu a vektory zahodí. Při přechodu na novější verzi SDK ověřit, zda je to opravené.

U OpenAI-kompatibilního endpointu správce schopnost zapne jen tehdy, když endpoint Batch API skutečně podporuje (včetně `/files`). Jinak dávka skončí chybou při odeslání. Gemini v režimu kompatibility s OpenAI (`…/v1beta/openai/`) zvládá chat a embeddingy, ale ne nahrávání souborů pro dávky. Pro dávky přes Gemini proto použijte nativního poskytovatele `Google`.

1. **Handler výsledků** – zaregistrujte v DI implementaci `IAIBatchResultHandler`:
   ```csharp
   public sealed class TranslationBatchHandler : IAIBatchResultHandler
   {
       public string Name => "PV.MyModule.Translations";

       public async Task HandleResultsAsync(AIBatchJob job, IAsyncEnumerable<AIBatchResult> results, CancellationToken cancellationToken)
       {
           await foreach (var result in results.WithCancellation(cancellationToken))
           {
               if (result.Succeeded)
               {
                   // result.CustomId → váš záznam, result.Text → odpověď modelu
               }
           }
       }

       // Volitelné: dávka jako celek selhala / vypršela / byla zrušena.
       public Task HandleFailureAsync(AIBatchJob job, CancellationToken cancellationToken) => Task.CompletedTask;
   }

   services.AddScoped<IAIBatchResultHandler, TranslationBatchHandler>();
   ```

   Handler má být idempotentní: když vyhodí výjimku, zpracování se při další kontrole zopakuje (nejvýš 5×).
2. **Odeslání dávky:**

   ```csharp
   var requests = items.Select(i => new AIBatchRequest
   {
       CustomId = i.Id,                       // 1–64 znaků: písmena, číslice, '-', '_'
       Messages = [new ChatMessage(ChatRole.User, $"Přelož do angličtiny: {i.Text}")],
       Options = new ChatOptions { Instructions = "Jsi překladatel.", MaxOutputTokens = 2000 },
   }).ToList();

   var job = await batchManager.SubmitAsync(settings.BatchModelId, requests, "PV.MyModule.Translations", reference: "obsah-123");
   ```

3. **Embeddingová dávka** – handler dostane vektory v `result.Embedding` (`float[]`), `result.Text` je prázdný:

   ```csharp
   var documents = articles.Select(a => new AIEmbeddingBatchRequest { CustomId = a.Id, Text = a.PlainText }).ToList();

   await batchManager.SubmitEmbeddingsAsync(settings.EmbeddingBatchModelId, documents, "PV.MyModule.Indexing");
   ```

   Typ dávky je v `job.Type` (`Chat` / `Embedding`), takže jeden handler může obsloužit oba druhy.

Úloha na pozadí **AI batch processing** kontroluje stav každých 5 minut (na farmě jen jedna instance díky distribuovanému zámku). Přehled a rušení dávek: **Nastavení → Umělá inteligence → Dávky**. Rozběhnutá dávka se dokončí i tehdy, když správce mezitím model zakáže. Když je modul s handlerem vypnutý, výsledky počkají, dokud se modul znovu nezapne.

## Statistika spotřeby

Klienti z `IAIClientFactory` i dávky se měří automaticky, v modulech není potřeba nic měnit. Výsledky jsou v **Nastavení → Umělá inteligence → Spotřeba**.

- **Modul:** spotřeba se připíše modulu, z jehož sestavení se továrna volá. U dávek rozhoduje sestavení handleru výsledků. Když AI volá sdílená knihovna za jiný modul, předejte ID modulu: `GetChatClientAsync(modelId, "MujModul")`. Přetížení existuje i pro embeddingy a obrázky.
- **Tokeny:** čísla hlášená poskytovatelem. Vstup zahrnuje tokeny z cache, výstup i uvažování modelu. Volání bez tohoto údaje se počítají zvlášť. Neúspěšná volání se nepočítají.
- **Uložení:** denní součty v tabulce `PV_AIUsageDaily`, den podle časového pásma webu. Zapisují se v odložené úloze po skončení požadavku a nemažou se. Z kódu se čtou přes `IAIUsageStore`.
- **Omezení:** klient se musí použít ve stejném scope Orchard Core, ve kterém vznikl, jinak se spotřeba ztratí. Přerušená streamovaná odpověď nemá údaj o tokenech. Dávky se počítají ke dni zpracování výsledků, a to v rozsahu, který handler přečetl.
- **Stránka:** filtr je v adrese, takže si pohled jde uložit do záložek. Grafy kreslí vlastní skript modulu (`wwwroot/usage.js`) bez knihovny. Graf ukazuje nejvýš 7 řad, zbytek slučuje do „Ostatní“.
- **Export do CSV:** jeden řádek na den, modul, připojení, model, typ a zpracování, se stejným filtrem jako stránka. UTF-8 s BOM, oddělovač a záhlaví podle jazyka administrace. Hodnoty, které by tabulkový procesor mohl vzít jako vzorec (například názvy modelů začínající `@`), dostanou na začátek apostrof.
- **Vlastní poskytovatel dávek** má vyplnit `AIBatchResult.Usage`.

## Lokalizace

Zdrojový překlad je v `PV.OrchardCore.AI.Core/Localization/cs/PV.OrchardCore.AI.Core.cs.po`. Hostitelská aplikace ho načítá ze své složky `Localization/cs`, soubor je proto potřeba do ní zkopírovat.

## Zatím chybí

- Google přes Vertex AI (přihlášení servisním účtem Google Cloud); zatím jen Gemini Developer API s klíčem,
- přehled, které moduly mají model vybraný (varování před zakázáním); statistika spotřeby ukazuje jen moduly, které ho už volaly,
- událost při změně embeddingového modelu (kvůli přeindexování),
- ceny ve statistice spotřeby (počítají se jen tokeny) a záznam jednotlivých volání.

## Vývoj

```shell
dotnet build PV.OrchardCore.AI.Core.slnx
```

Vydání nové verze popisuje [RELEASING.md](RELEASING.md).

## Licence

[MIT](LICENSE) © 2023–současnost [Patrik Volka](https://patrik-volka.cz)
