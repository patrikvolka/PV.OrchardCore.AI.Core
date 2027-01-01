# PV AI Core for Orchard Core

**English** · [Čeština](README.cs.md)

[![NuGet version](https://img.shields.io/nuget/v/PatrikVolka.OrchardCore.AI.Core?label=NuGet)](https://www.nuget.org/packages/PatrikVolka.OrchardCore.AI.Core)
[![NuGet downloads](https://img.shields.io/nuget/dt/PatrikVolka.OrchardCore.AI.Core?label=NuGet%20downloads)](https://www.nuget.org/packages/PatrikVolka.OrchardCore.AI.Core)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

**NuGet package:** [`PatrikVolka.OrchardCore.AI.Core`](https://www.nuget.org/packages/PatrikVolka.OrchardCore.AI.Core)

`PV.OrchardCore.AI.Core` and `PatrikVolka.OrchardCore.AI.Core` are the same module: the first is the project name and the Orchard Core feature ID, the second is the package ID on nuget.org, where the `PV.` prefix is reserved. The module is free under the MIT license and needs no license key.

An [Orchard Core](https://orchardcore.net) module that gives other modules shared access to AI. Administrators set up connections and enable models in one place. Modules then offer only the enabled models and call them through the standard `Microsoft.Extensions.AI` interfaces. On its own, the module adds no AI features to the website.

The administrator guide is in [GUIDE.md](GUIDE.md).

## Features

- **Providers:** OpenAI and compatible APIs (LiteLLM, Ollama, LM Studio, vLLM…), Anthropic, Google Gemini
- **Model types:** chat, embeddings, image generation
- **Catalog of enabled models** with their capabilities (tools, image input, JSON output, batches)
- **Batch processing** through the providers' Batch APIs, with results delivered to the module in the background
- **Usage statistics:** tokens by module, model and day, with filters, charts and CSV export
- **Encrypted keys**, separate for each tenant
- **`<ai-model-picker>`** tag helper for module settings
- **Test page** in the admin for chat, embeddings and batches

### What has been tested

| Area | Status |
|---|---|
| Google: chat, embeddings, chat and embedding batches | tested against the real API |
| OpenAI-compatible: chat, embeddings | tested against Gemini in its OpenAI compatibility mode |
| Anthropic | **experimental**, not yet tested against the real API |
| OpenAI-format batches (`/files` + `/batches`) | **experimental**, not yet tested against the real API |
| Image generation (Imagen, DALL·E, gpt-image) | **experimental**, not yet tested against the real API |

Reports of your experience are welcome in [Issues](https://github.com/patrikvolka/PV.OrchardCore.AI.Core/issues).

## Requirements

- Orchard Core **3.0.2**
- .NET **10**

The module version follows the Orchard Core version it is built for.

## Installation

Add the package to your Orchard Core **web project**, even if another module already depends on it. Orchard Core registers a module only when the web project references it directly:

```shell
dotnet add package PatrikVolka.OrchardCore.AI.Core
```

To use the source code instead, reference the project from your web project:

```xml
<ProjectReference Include="..\PV.OrchardCore.AI.Core\PV.OrchardCore.AI.Core\PV.OrchardCore.AI.Core.csproj" />
```

Run the site, enable **AI Core** in **Tools → Features** (category *Artificial Intelligence*) and continue in **Settings → Artificial Intelligence → Connections**.

## Concepts

- **Connection:** endpoint, provider, authentication (none / Bearer token / custom header) and timeout. Keys are encrypted with ASP.NET Core Data Protection.
- **Model catalog:** for each connection, the administrator enables models and confirms their type and capabilities.
- **Modules** let the administrator pick a model from the catalog and store only its stable ID.

Permission: `ManageAIConnections`, granted by default to Administrator only. It decides where the server sends data, so give it only to trusted administrators.

## Providers

| Provider | Library | Endpoints | Embeddings | Image generation |
|---|---|---|---|---|
| `OpenAICompatible` | `Microsoft.Extensions.AI.OpenAI` | OpenAI, LiteLLM, Ollama (`/v1`), LM Studio, vLLM, llama.cpp server, LocalAI and other OpenAI-compatible APIs | yes | yes, `/images/generations` |
| `Anthropic` | official `Anthropic` SDK | `https://api.anthropic.com` (default) | no | no |
| `Google` | official `Google.GenAI` SDK | Gemini Developer API `https://generativelanguage.googleapis.com` (default) | yes | yes, Imagen |

- Example URLs: OpenAI `https://api.openai.com/v1`, LiteLLM `http://localhost:4000`, Ollama `http://localhost:11434/v1`, LM Studio `http://localhost:1234/v1`.
- The native providers need an API key and their URL can stay empty.
- The Anthropic chat client limits the output to 16,000 tokens by default. Change it with `ChatOptions.MaxOutputTokens`.
- Gemini "…-image" models return images in a chat response as `DataContent`, so their catalog type is **Chat**. The type **Image generation** is for dedicated generators (Imagen, DALL·E, gpt-image).
- To add a provider, register another implementation of `IAIProvider`. Image generation and batches are the optional interfaces `IAIImageGenerationProvider` and `IAIBatchProvider`.

## Using it in your module

1. Reference the package and add the dependency to the manifest:

   ```csharp
   Dependencies = new[] { "PV.OrchardCore.AI.Core" }
   ```

2. Let the administrator pick a model in the settings of your module:

   ```cshtml
   @addTagHelper *, PV.OrchardCore.AI.Core

   <ai-model-picker asp-for="ChatModelId" model-type="Chat" capabilities="Tools" />
   ```

   Attributes: `model-type` (`Chat` / `Embedding` / `Image`), `capabilities` (`Tools`, `Vision`, `JsonOutput`, `Batch`, or a combination such as `"Tools, Vision"`), `allow-empty` (default `true`). For your own UI, use `IAIModelCatalog.GetEnabledModelsAsync(type, capabilities)`.

3. Call the model:

   ```csharp
   try
   {
       using var client = await aiClientFactory.GetChatClientAsync(settings.ChatModelId);
       var response = await client.GetResponseAsync(prompt);
       return response.Text;
   }
   catch (AIModelNotAvailableException)
   {
       // The model was disabled or deleted: hide the AI feature or show "AI is not configured".
   }
   ```

   `GetEmbeddingGeneratorAsync` returns an embedding generator. To show AI features only when a model is available, check `await aiModelCatalog.FindModelAsync(id) is not null`.

4. Image generation needs a model of the type `Image`. `IImageGenerator` is experimental in `Microsoft.Extensions.AI`, so your project needs `<NoWarn>$(NoWarn);MEAI001</NoWarn>`:

   ```csharp
   using var generator = await aiClientFactory.GetImageGeneratorAsync(settings.ImageModelId);
   var response = await generator.GenerateImagesAsync(prompt, new ImageGenerationOptions { Count = 1 });

   // gpt-image and Imagen return data (DataContent), DALL·E returns a temporary URL by default (UriContent).
   var image = response.Contents.OfType<DataContent>().FirstOrDefault();
   ```

   Do not set `ResponseFormat` for every model: gpt-image rejects the `response_format` parameter.

## Batch processing

For large volumes that can wait, such as translations, bulk classification or embedding documents for search. Providers usually charge half the price and return results within 24 hours.

| Provider | Chat batches | Embedding batches | How |
|---|---|---|---|
| `Anthropic` | yes | no | Message Batches API |
| `Google` | yes | yes | Gemini Batch API, inline requests (about 20 MB in total) |
| `OpenAICompatible` | yes | yes | JSONL file through `/files` + `/batches`; local servers such as Ollama or LM Studio usually do not support it |

The model must have the **Batches** capability enabled in the catalog. For OpenAI-compatible endpoints, enable it only if the endpoint really supports the Batch API, including `/files`. Gemini in its OpenAI compatibility mode does not, so use the native `Google` provider for Gemini batches.

1. Register a result handler:

   ```csharp
   public sealed class TranslationBatchHandler : IAIBatchResultHandler
   {
       public string Name => "MyModule.Translations";

       public async Task HandleResultsAsync(AIBatchJob job, IAsyncEnumerable<AIBatchResult> results, CancellationToken cancellationToken)
       {
           await foreach (var result in results.WithCancellation(cancellationToken))
           {
               if (result.Succeeded)
               {
                   // result.CustomId → your record, result.Text → the answer
               }
           }
       }

       // Optional: the whole batch failed, expired or was cancelled.
       public Task HandleFailureAsync(AIBatchJob job, CancellationToken cancellationToken) => Task.CompletedTask;
   }

   services.AddScoped<IAIBatchResultHandler, TranslationBatchHandler>();
   ```

   Make the handler idempotent: if it throws, processing is repeated at the next check, at most 5 times.

2. Submit the batch:

   ```csharp
   var requests = items.Select(i => new AIBatchRequest
   {
       CustomId = i.Id, // 1–64 characters: letters, digits, '-', '_'
       Messages = [new ChatMessage(ChatRole.User, $"Translate into English: {i.Text}")],
       Options = new ChatOptions { Instructions = "You are a translator.", MaxOutputTokens = 2000 },
   }).ToList();

   var job = await batchManager.SubmitAsync(settings.BatchModelId, requests, "MyModule.Translations", reference: "content-123");
   ```

3. For embeddings, use `SubmitEmbeddingsAsync` with `AIEmbeddingBatchRequest { CustomId, Text }`. The handler gets the vectors in `result.Embedding`.

A background task checks the batches every 5 minutes. On a web farm, a distributed lock lets only one instance do it. Administrators can see and cancel batches in **Settings → Artificial Intelligence → Batches**. If the module with the handler is disabled, the results wait until it is enabled again.

## Usage statistics

Clients from `IAIClientFactory` and batches are measured automatically, so modules need no changes. Administrators see the results in **Settings → Artificial Intelligence → Usage**.

- **Module:** the usage belongs to the module whose assembly calls the factory. For batches, it is the assembly of the result handler. If a shared library calls AI on behalf of another module, pass the module ID: `GetChatClientAsync(modelId, "MyModule")`. The overload also exists for embeddings and images.
- **Tokens:** numbers reported by the provider. Input includes cached tokens, output includes reasoning. Calls without this data are counted separately. Failed calls are not counted.
- **Storage:** daily totals in the table `PV_AIUsageDaily`, by day in the time zone of the site. They are written in a deferred task after the request ends and are never deleted. To read them from code, use `IAIUsageStore`.
- **Limits:** a client must be used within the Orchard Core scope in which it was created, otherwise its usage is lost. An interrupted streamed answer has no token data. Batches are counted on the day their results are processed, including the part the handler has read.
- **Page:** filters are in the URL, so a view can be bookmarked. Charts are drawn by the module's own script (`wwwroot/usage.js`), with no chart library. The chart shows at most 7 series, the rest is merged into "Other".
- **CSV export:** one row per day, module, connection, model, type and processing, with the same filters as the page. UTF-8 with BOM; the separator and headers follow the admin language. Values that a spreadsheet could take for a formula, such as model names starting with `@`, get a leading apostrophe.
- **Custom batch providers** should fill in `AIBatchResult.Usage`.

## Localization

All texts are localizable. For the Czech translation, copy `PV.OrchardCore.AI.Core/Localization/cs/PV.OrchardCore.AI.Core.cs.po` to `Localization/cs/` of your web project. Code comments are in Czech.

## Known limitations

- Google works only through the Gemini Developer API with a key, not through Vertex AI.
- There is no overview of which modules have a model selected. Usage statistics show only modules that have already called it.
- Modules are not notified when an embedding model changes, so they must handle reindexing themselves.
- Usage is counted in tokens only, without prices. Individual calls and their content are not logged.

## Development

```shell
dotnet build PV.OrchardCore.AI.Core.slnx
```

Publishing a new version is described in [RELEASING.md](RELEASING.md).

## License

[MIT](LICENSE) © 2023–present [Patrik Volka](https://patrik-volka.cz)
