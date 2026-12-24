// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.HoldTools;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The Shape and the Pull tool say in words which of their choices is on: a bare bool would be written as an empty
/// value or left out, and a screen reader then says nothing.
/// </summary>
public sealed class HoldToolPressedTests
{
    [Theory]
    [InlineData(ShapeStrokeTool.Points, "Points true, Eraser false, Brush false")]
    [InlineData(ShapeStrokeTool.Eraser, "Points false, Eraser true, Brush false")]
    [InlineData(ShapeStrokeTool.Brush, "Points false, Eraser false, Brush true")]
    public async Task TheShapeToolsChoices(ShapeStrokeTool tool, string expected) =>
        Assert.Equal(expected, await PressedAsync<ShapeStrokeToolbar>(nameof(ShapeStrokeToolbar.Tool), tool));

    [Theory]
    [InlineData(false, "Pull true, Squeeze false")]
    [InlineData(true, "Pull false, Squeeze true")]
    public async Task ThePullToolsChoices(bool squeeze, string expected) =>
        Assert.Equal(expected, await PressedAsync<HoldPullRow>(nameof(HoldPullRow.Squeeze), squeeze));

    private static async Task<string> PressedAsync<TRow>(string parameter, object value)
        where TRow : IComponent
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [parameter] = value });
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<TRow>(parameters)).ToHtmlString());
        return string.Join(", ", Regex.Matches(html, "aria-pressed=\"(true|false)\"[^>]*>([^<]+)<").Select(m => $"{m.Groups[2].Value} {m.Groups[1].Value}"));
    }
}
