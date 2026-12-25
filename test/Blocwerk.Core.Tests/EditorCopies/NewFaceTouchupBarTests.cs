// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The touch-up bar's new face: which walls have it in each of the five steps, and what its buttons do.</summary>
public sealed class NewFaceTouchupBarTests : EditorCopyTests
{
    private const string NewBar = "class=\"touchup-bar\"";
    private const string OldBar = "hold-touchup-toolbar";

    [Theory]
    [InlineData(nameof(TouchupStep))]
    [InlineData(nameof(CarryoverReview))]
    [InlineData(nameof(CarryoverStepper))]
    [InlineData(nameof(PanelOverlapStepper))]
    [InlineData(nameof(CrossGenLinkTool))]
    public async Task AStep_ShowsTheNewFace_WhenTheSwitchHasItsWall(string step)
    {
        await using var copy = await OpenAsync(step, EditorWall.WallId);

        Assert.Contains(NewBar, copy.Page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(OldBar, copy.Page.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(nameof(TouchupStep))]
    [InlineData(nameof(CarryoverReview))]
    [InlineData(nameof(CarryoverStepper))]
    [InlineData(nameof(PanelOverlapStepper))]
    [InlineData(nameof(CrossGenLinkTool))]
    public async Task AStep_ShowsTodaysFace_WhenTheSwitchNamesAnotherWall(string step)
    {
        await using var copy = await OpenAsync(step, EditorWall.Id(0xA1));

        Assert.Contains(OldBar, copy.Page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(NewBar, copy.Page.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(nameof(TouchupStep), true)]
    [InlineData(nameof(PanelOverlapStepper), false)]
    public async Task TheToolsTitles_NameTheKeys_OnlyWhereTheStepHasThem(string step, bool hasKeys)
    {
        await using var copy = await OpenAsync(step, EditorWall.WallId);

        var titles = copy.Page.Elements.Where(e => e.Tag == "button" && e["class"] == "wall-tool").Select(e => e["title"]).ToList();

        Assert.Equal(4, titles.Count);
        Assert.Equal(hasKeys, titles.Contains("Add a hold (A)"));
        Assert.Equal(hasKeys, !titles.Contains("Add a hold"));
    }

    [Fact]
    public async Task Add_IsPressedByOnePress_AndLetGoByTheNext()
    {
        await using var copy = await OpenAsync(nameof(TouchupStep), EditorWall.WallId);
        Assert.Equal("false", Pressed(copy));

        await copy.PressAsync("Add a hold");
        Assert.Equal("true", Pressed(copy));

        await copy.PressAsync("Add a hold");
        Assert.Equal("false", Pressed(copy));
    }

    [Fact]
    public async Task Bigger_ByTheKeyboard_MakesTheSizeOneLarger()
    {
        await using var copy = await OpenAsync(nameof(TouchupStep), EditorWall.WallId);
        var before = Size(copy);

        await copy.FireAsync("bigger by the keyboard", "click", p => p.Button("Bigger"), new MouseEventArgs { Detail = 0 });

        Assert.Equal(before + 1, Size(copy));
    }

    private static string Pressed(PageCopy copy) => copy.Page.Button("Add a hold")!["aria-pressed"];

    private static int Size(PageCopy copy) =>
        int.Parse(Assert.Single(copy.Page.Elements, e => e.Tag == "output").Text, System.Globalization.CultureInfo.InvariantCulture);

    private static Task<PageCopy> OpenAsync(string step, Guid switched) => TouchupBarPlaces.OpenAsync(
        step,
        services => services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = switched.ToString() })
            .Build())));
}
