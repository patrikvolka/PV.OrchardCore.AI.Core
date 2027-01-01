using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace PV.OrchardCore.AI.Core;

/// <summary>
/// Registrace statických prostředků modulu (<c>wwwroot</c>).
/// </summary>
public sealed class ResourceManagementOptionsConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private const string Version = "3.0.2";

    private static readonly ResourceManifest _manifest = CreateManifest();

    /// <inheritdoc/>
    public void Configure(ResourceManagementOptions options) => options.ResourceManifests.Add(_manifest);

    private static ResourceManifest CreateManifest()
    {
        var manifest = new ResourceManifest();

        manifest.DefineStyle("PV-AI-Usage").SetUrl("~/PV.OrchardCore.AI.Core/usage.css").SetVersion(Version);
        manifest.DefineScript("PV-AI-Usage").SetUrl("~/PV.OrchardCore.AI.Core/usage.js").SetVersion(Version);

        return manifest;
    }
}
