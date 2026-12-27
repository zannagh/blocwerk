// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>Words in a drawing, one line under the other around a point. Code, because Razor takes a "text" tag for its own.</summary>
public sealed class SvgWords : ComponentBase
{
    // From the middle of a capital letter down to its foot, in font sizes. dominant-baseline is not used: where a
    // drawing's unit is many pixels, WebKit rounds the font's height to whole units and the words stand too high.
    private const double Foot = 0.36;

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<string> Lines { get; set; } = [];

    [Parameter]
    public double X { get; set; }

    [Parameter]
    public double Y { get; set; }

    [Parameter]
    public double Size { get; set; }

    [Parameter]
    public string? Class { get; set; }

    /// <summary>Gets or sets a value indicating whether the words keep their size on screen when a script zooms the drawing in.</summary>
    [Parameter]
    public bool Scales { get; set; }

    /// <summary>Gets or sets a value indicating whether that size is the one of the whole floor, not of the drawing as first shown.</summary>
    [Parameter]
    public bool AtWhole { get; set; }

    /// <summary>A number as a drawing's attribute has it.</summary>
    public static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "text");
        builder.AddAttribute(1, "class", Class);
        builder.AddAttribute(2, "font-size", Number(Size));
        if (Scales)
        {
            builder.AddAttribute(7, "data-at", $"{Number(X)} {Number(Y)}");
            builder.AddAttribute(8, "data-ref", AtWhole ? "whole" : null);
        }

        var top = Y - ((Lines.Count - 1) * Size * 0.6) + (Size * Foot);
        for (var i = 0; i < Lines.Count; i++)
        {
            builder.OpenElement(3, "tspan");
            builder.AddAttribute(4, "x", Number(X));
            builder.AddAttribute(5, "y", Number(top + (i * Size * 1.2)));
            builder.AddContent(6, Lines[i]);
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
