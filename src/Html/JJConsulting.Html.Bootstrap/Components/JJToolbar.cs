using JJConsulting.Html.Bootstrap.Abstractions;
using JJConsulting.Html.Extensions;

namespace JJConsulting.Html.Bootstrap.Components;

public sealed class JJToolbar : HtmlComponent
{
    private const string FloatEndCssClass = "float-end";

    public List<HtmlBuilder?> Items { get; set; } = [];

    protected override HtmlBuilder BuildHtml()
    {
        var leftItems = new List<HtmlBuilder>();
        var rightItems = new List<HtmlBuilder>();

        foreach (var htmlBuilder in Items)
        {
            if (htmlBuilder == null)
                continue;

            if (IsFloatEnd(htmlBuilder))
                rightItems.Add(htmlBuilder);
            else
                leftItems.Add(htmlBuilder);
        }

        // Floated items are displayed from right to left, so the first one stays at the far right.
        rightItems.Reverse();

        var html = HtmlBuilder.Div()
            .WithNameAndId(Name)
            .WithAttributes(Attributes)
            .WithCssClass("d-flex flex-wrap align-items-center justify-content-between gap-2")
            .WithCssClass(CssClass);

        if (leftItems.Count > 0)
            html.Append(GetGroupHtml(leftItems));

        if (rightItems.Count > 0)
            html.Append(GetGroupHtml(rightItems).WithCssClass("ms-auto"));

        return html;
    }

    private static HtmlBuilder GetGroupHtml(List<HtmlBuilder> items)
    {
        var group = HtmlBuilder.Div().WithCssClass("d-flex flex-wrap align-items-center gap-2");

        foreach (var item in items)
            group.Append(item);

        return group;
    }

    private static bool IsFloatEnd(HtmlBuilder htmlBuilder)
    {
        if (!htmlBuilder.TryGetAttribute("class", out var cssClass) || string.IsNullOrEmpty(cssClass))
            return false;

        return cssClass!.Split(' ').Contains(FloatEndCssClass);
    }
}
