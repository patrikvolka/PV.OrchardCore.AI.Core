using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Localization;
using PV.OrchardCore.AI.Core.Models;
using PV.OrchardCore.AI.Core.Services;

namespace PV.OrchardCore.AI.Core.TagHelpers;

/// <summary>
/// Výběr modelu pro nastavení modulů. Nabízí jen modely povolené v AI.Core, filtrované podle typu a schopností.
/// <code>
/// @addTagHelper *, PV.OrchardCore.AI.Core
/// &lt;ai-model-picker asp-for="ChatModelId" model-type="Chat" capabilities="Tools" /&gt;
/// </code>
/// Do vlastnosti se ukládá stabilní ID položky katalogu (<see cref="AIModelInfo.Id"/>).
/// </summary>
[HtmlTargetElement("ai-model-picker", Attributes = ForAttributeName, TagStructure = TagStructure.WithoutEndTag)]
public sealed class AIModelPickerTagHelper(
    IAIModelCatalog catalog,
    HtmlEncoder htmlEncoder,
    IStringLocalizer<AIModelPickerTagHelper> localizer) : TagHelper
{
    private const string ForAttributeName = "asp-for";

    private readonly IStringLocalizer S = localizer;

    [HtmlAttributeName(ForAttributeName)]
    public ModelExpression For { get; set; } = default!;

    /// <summary>Typ modelu (<c>Chat</c> nebo <c>Embedding</c>).</summary>
    [HtmlAttributeName("model-type")]
    public AIModelType ModelType { get; set; } = AIModelType.Chat;

    /// <summary>Požadované schopnosti, např. <c>Tools</c> nebo <c>Tools, Vision</c>.</summary>
    [HtmlAttributeName("capabilities")]
    public AICapabilities Capabilities { get; set; }

    /// <summary>Nabídnout prázdnou volbu („bez AI“). Výchozí <c>true</c>.</summary>
    [HtmlAttributeName("allow-empty")]
    public bool AllowEmpty { get; set; } = true;

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var models = await catalog.GetEnabledModelsAsync(ModelType, Capabilities);
        var fullName = ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(For.Name);
        var current = For.Model as string;

        output.TagName = "select";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("name", fullName);

        if (!output.Attributes.ContainsName("id"))
        {
            output.Attributes.SetAttribute("id", TagBuilder.CreateSanitizedId(fullName, "_"));
        }

        if (!output.Attributes.ContainsName("class"))
        {
            output.Attributes.SetAttribute("class", "form-select");
        }

        var content = output.Content;

        if (AllowEmpty)
        {
            AppendOption(content, string.Empty, S["(no AI model)"], string.IsNullOrEmpty(current));
        }

        var currentIsAvailable = string.IsNullOrEmpty(current) || models.Any(m => m.Id == current);
        if (!currentIsAvailable)
        {
            // Uložený model už není povolený – ponechat ho vybraný, aby se uložením formuláře tiše nezměnil.
            AppendOption(content, current!, S["Unavailable model ({0})", current!], selected: true);
        }

        foreach (var group in models.GroupBy(m => m.ConnectionDisplayName))
        {
            content.AppendHtml($"<optgroup label=\"{htmlEncoder.Encode(group.Key)}\">");

            foreach (var model in group)
            {
                AppendOption(content, model.Id, model.DisplayName, model.Id == current);
            }

            content.AppendHtml("</optgroup>");
        }

        if (!currentIsAvailable)
        {
            output.PostElement.AppendHtml($"<div class=\"text-danger small mt-1\">{htmlEncoder.Encode(S["The selected AI model is no longer enabled. Select another one."])}</div>");
        }
        else if (models.Count == 0)
        {
            output.PostElement.AppendHtml($"<div class=\"hint\">{htmlEncoder.Encode(S["No suitable AI model is enabled. Enable one in Settings → Artificial Intelligence → Connections."])}</div>");
        }
    }

    private void AppendOption(TagHelperContent content, string value, string text, bool selected)
    {
        content.AppendHtml(
            $"<option value=\"{htmlEncoder.Encode(value)}\"{(selected ? " selected" : string.Empty)}>{htmlEncoder.Encode(text)}</option>");
    }
}
