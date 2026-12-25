// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Configuration;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>What the new editor's rail and menus do on a wide screen, where they replace today's toolbar: nothing of it may be lost.</summary>
public sealed class NewFaceWideTests
{
    [Fact]
    public async Task EveryTool_IsInTheRailOrBehindIt_AndNamesItsKey()
    {
        await using var copy = await OpenAsync();
        var keys = new Dictionary<string, string>();
        foreach (var (group, ids) in WallEditorGroups.Bar.Where(g => g.Items.Length > 1))
        {
            await PressCornerAsync(copy, group);
            foreach (var row in copy.Page.Elements.Where(e => e["class"] == "wall-row").ToList())
            {
                var key = Regex.Match(row.Inner, "<kbd[^>]*>(.)</kbd>").Groups[1].Value;
                keys[row.Text[..^key.Length].Trim()] = key;
            }

            Assert.Equal(ids.Length, copy.Page.Elements.Count(e => e["class"] == "wall-row"));
            await PressCornerAsync(copy, group);
        }

        Assert.Equal(WallEditorGroups.Bar.Where(g => g.Items.Length > 1).Sum(g => g.Items.Length), keys.Count);
        Assert.Equal("A", keys["Add hold"]);
        Assert.Equal("W", keys["Pull direction"]);
        Assert.Equal("Select / Move (M)", Tool(copy, "Select")["title"]);
        Assert.Equal("Edit wall border (B)", Border(copy)["title"]);
    }

    [Fact]
    public async Task TheCorner_OpensTheRelatives_AndLeavesTheToolInTheHand()
    {
        await using var copy = await OpenAsync();
        await PressCornerAsync(copy, "Shape");

        Assert.Equal("true", Tool(copy, "Select")["aria-pressed"]);
        Assert.Equal("true", Tool(copy, "Shape")["aria-expanded"]);
        Assert.Single(copy.Page.Elements, e => e["class"] == "wall-sheet");
        Assert.DoesNotContain("@on", copy.Page.Html, StringComparison.Ordinal);      // an event Blazor does not know is written out as text
    }

    [Theory]
    [InlineData(false, "false")]
    [InlineData(true, "true")]
    public async Task SelectPressedAgain_IsPutAway_OnAWideScreenOnly(bool phone, string pressed)
    {
        await using var copy = await OpenAsync(phone);
        if (Tool(copy, "Select")["aria-pressed"] != "true")
        {
            await PressAsync(copy, "Select");
        }

        await PressAsync(copy, "Select");

        Assert.Equal(pressed, Tool(copy, "Select")["aria-pressed"]);
    }

    [Theory]
    [InlineData("Select")]
    [InlineData("Shape")]
    [InlineData("border")]
    public async Task ATool_PressedBySomebodyWhoSawItOff_StaysOn_ThoughItIsOnByNow(string tool)
    {
        await using var copy = await OpenAsync();
        LiveElement Button() => tool == "border" ? Border(copy) : Tool(copy, tool);
        await copy.FireAsync("pick it", "toolpress", _ => Button(), new ToolPressEventArgs());
        Assert.Equal("true", Button()["aria-pressed"]);

        await copy.FireAsync("press what was still off on the screen", "toolpress", _ => Button(), new ToolPressEventArgs());

        Assert.Equal("true", Button()["aria-pressed"]);
        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == "wall-sheet");
    }

    [Fact]
    public async Task TheBorder_IsAToolOfTheRail()
    {
        await using var copy = await OpenAsync();
        await copy.FireAsync("pick the border", "click", _ => Border(copy), new MouseEventArgs());
        Assert.Equal("true", Border(copy)["aria-pressed"]);
        await copy.FireAsync("put it away", "click", _ => Border(copy), new MouseEventArgs());
        Assert.Equal("false", Border(copy)["aria-pressed"]);
    }

    [Fact]
    public async Task ThePanel_HasTheLayersAtAnyTime_AndAllFieldsOfAPickedHold()
    {
        await using var copy = await OpenAsync();
        Assert.Contains(copy.Page.Elements, e => e["class"] == "wall-layers");
        Assert.False(SaysWhereTheFieldsAre(copy));

        await copy.TapAsync(EditorWall.Pocket);

        var card = Assert.Single(copy.Page.Elements, e => e["class"].Contains("wall-hold-card", StringComparison.Ordinal));
        Assert.All(["Name:", "Type:", "Kickboard:", "Material:", "Colour:", "Size:"], word => Assert.Contains(word, card.Text, StringComparison.Ordinal));
        Assert.True(SaysWhereTheFieldsAre(copy));
    }

    [Fact]
    public async Task ThePickedHold_HasALineOfItsOwn_AboveAllHolds_UntilItIsLetGo()
    {
        await using var copy = await OpenAsync();
        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == "wall-picked");

        await copy.TapAsync(EditorWall.Pocket);
        var line = Assert.Single(copy.Page.Elements, e => e["class"] == "wall-picked");
        Assert.Equal(EditorWall.Pocket.ToString(), line["data-hold"]);
        Assert.Same(line, copy.Page.Elements.Last(e => e["data-hold"].Length > 0));

        await copy.FireAsync("let go", "click", p => p.Find("click", e => e["aria-label"] == "Let go of this hold"), new MouseEventArgs());
        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == "wall-picked");
    }

    [Fact]
    public async Task AVisitBegins_WithSelect()
    {
        await using var copy = await OpenAsync();
        Assert.Equal("true", Tool(copy, "Select")["aria-pressed"]);
    }

    [Fact]
    public async Task APressOnAHold_ClosesTheMenu_AndDoesNothingElse()
    {
        await using var copy = await OpenAsync();
        await copy.KeyAsync("d");
        await PressCornerAsync(copy, "Mark");
        await copy.TapAsync(EditorWall.Pocket);
        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == "wall-sheet");
        Assert.Contains(copy.Page.Elements, e => e["data-hold"] == EditorWall.Pocket.ToString());
        Assert.Equal("Saved", Assert.Single(copy.Page.Elements, e => e["class"] == "wall-top-save").Text);
    }

    [Theory]
    [InlineData("More", "wall-sheet")]
    [InlineData("Layers and highlights", "wall-layers is-open")]
    public async Task Escape_ClosesWhatIsOpen_BeforeItTakesBackAStep(string button, string menu)
    {
        await using var copy = await OpenAsync();
        await PressAsync(copy, "Mark");
        await copy.TapAsync(EditorWall.Pocket);
        Assert.Contains("Escape", copy.Keys);
        await copy.FireAsync($"open {button}", "click", p => p.Find("click", e => e.Tag == "button" && e["aria-label"] == button), new MouseEventArgs());

        await copy.KeyAsync("Escape");
        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == menu);
        Assert.Contains("Escape", copy.Keys);
        await copy.KeyAsync("Escape");
        Assert.DoesNotContain("Escape", copy.Keys);
    }

    private static LiveElement Tool(PageCopy copy, string group) => Assert.Single(copy.Page.Elements, e => e["data-group"] == group);

    private static bool SaysWhereTheFieldsAre(PageCopy copy) => copy.Page.Elements.Any(e => e.Inner.Contains("wall-side-hint", StringComparison.Ordinal));

    private static LiveElement Border(PageCopy copy) =>
        Assert.Single(copy.Page.Elements, e => e["class"].StartsWith("wall-tool ", StringComparison.Ordinal) && e["title"].StartsWith("Edit wall border", StringComparison.Ordinal));

    private static Task PressAsync(PageCopy copy, string group) =>
        copy.FireAsync($"press {group}", "click", _ => Tool(copy, group), new MouseEventArgs());

    private static Task PressCornerAsync(PageCopy copy, string group) => copy.FireAsync(
        $"press the corner of {group}",
        "click",
        p => p.Elements.Where(e => e.Tag == "i").ElementAt(WallEditorGroups.Bar.Where(g => g.Items.Length > 1).TakeWhile(g => g.Name != group).Count()),
        new MouseEventArgs());

    private static Task<PageCopy> OpenAsync(bool phone = false) => PageCopy.OpenAsync<WallPhotoEditor>(
        copy =>
        {
            var given = EditorPlaces.Panel(copy, EditorWall.Panel, EditorWall.Holds());
            given[nameof(WallPhotoEditor.CanEditShape)] = true;
            given[nameof(WallPhotoEditor.Page)] = new WallEditorPage(1, 2, true, copy.Host("Close"), copy.Host<int>("Step"), default, "The Attic");
            return given;
        },
        services => services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = EditorWall.WallId.ToString() })
            .Build())),
        phone);
}
