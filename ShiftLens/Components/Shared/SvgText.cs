using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace ShiftLens.Components.Shared;

public sealed class SvgText : ComponentBase
{
    [Parameter] public string? X { get; set; }
    [Parameter] public string? Y { get; set; }
    [Parameter] public string? TextAnchor { get; set; }
    [Parameter] public string? Transform { get; set; }
    [Parameter] public string? Class { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "text");
        if (X is not null) builder.AddAttribute(1, "x", X);
        if (Y is not null) builder.AddAttribute(2, "y", Y);
        if (TextAnchor is not null) builder.AddAttribute(3, "text-anchor", TextAnchor);
        if (Transform is not null) builder.AddAttribute(4, "transform", Transform);
        if (Class is not null) builder.AddAttribute(5, "class", Class);
        builder.AddContent(6, ChildContent);
        builder.CloseElement();
    }
}
