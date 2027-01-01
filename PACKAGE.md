# PV AI Core for Orchard Core

Shared AI access for [Orchard Core](https://orchardcore.net/) 3.0.1 modules (.NET 10). Administrators set up connections and enable models in one place; modules call them through the standard `Microsoft.Extensions.AI` interfaces. On its own, the module adds no AI features to the website.

## Features

- OpenAI and compatible APIs (LiteLLM, Ollama, LM Studio, vLLM), Anthropic, Google Gemini
- Chat, embeddings and image generation
- Catalog of enabled models and an `<ai-model-picker>` tag helper for module settings
- Batch processing with results delivered in the background
- Usage statistics: tokens by module, model and day, with filters, charts and CSV export
- Keys encrypted separately for each tenant

Anthropic, batches in the OpenAI format and image generation are **experimental**: they have not yet been tested against the real APIs.

## Installation

1. Add the package to your Orchard Core web project, even if another module already depends on it:

   ```shell
   dotnet add package PatrikVolka.OrchardCore.AI.Core
   ```

2. Run the website and enable **AI Core** in **Tools → Features**.
3. In **Settings → Artificial Intelligence → Connections**, add a connection and enable its models.

For the Czech translation, copy [PV.OrchardCore.AI.Core.cs.po](https://github.com/patrikvolka/PV.OrchardCore.AI.Core/blob/main/PV.OrchardCore.AI.Core/Localization/cs/PV.OrchardCore.AI.Core.cs.po) to `Localization/cs/` of your web project.

## Usage in a module

```csharp
using var client = await aiClientFactory.GetChatClientAsync(settings.ChatModelId);
var response = await client.GetResponseAsync(prompt);
```

## Documentation

- Source code: [PV.OrchardCore.AI.Core on GitHub](https://github.com/patrikvolka/PV.OrchardCore.AI.Core)
- Administrator guide: [English](https://github.com/patrikvolka/PV.OrchardCore.AI.Core/blob/main/GUIDE.md), [Czech](https://github.com/patrikvolka/PV.OrchardCore.AI.Core/blob/main/NAVOD.md)
- Developer documentation: [English](https://github.com/patrikvolka/PV.OrchardCore.AI.Core/blob/main/README.md), [Czech](https://github.com/patrikvolka/PV.OrchardCore.AI.Core/blob/main/README.cs.md)
- [Report an issue](https://github.com/patrikvolka/PV.OrchardCore.AI.Core/issues)

The module ID in Orchard Core is `PV.OrchardCore.AI.Core`. The first three numbers of the package version match the Orchard Core version. The fourth is the package revision.

License: MIT. The module is free, including commercial use, and needs no license key.
