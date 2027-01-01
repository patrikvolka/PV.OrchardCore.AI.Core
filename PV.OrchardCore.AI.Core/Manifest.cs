using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "AI Core",
    Id = "PV.OrchardCore.AI.Core",
    Author = "Patrik Volka",
    Website = "https://patrik-volka.cz",
    Version = "3.0.2",
    Description = "Manages connections to AI providers (OpenAI-compatible APIs including local LLMs, Anthropic, Google) and the catalog of enabled models offered to other modules.",
    Dependencies = new[] { "OrchardCore.Settings" },
    Category = "Artificial Intelligence",
    Tags = new[] { "ai", "llm", "openai", "ollama", "litellm" }
)]
