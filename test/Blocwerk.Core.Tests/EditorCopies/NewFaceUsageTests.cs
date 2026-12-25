// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The new face's highlight "Usage": its steps, and that its holds are on the page only while it is on.</summary>
public sealed class NewFaceUsageTests
{
    private int asked;
    private bool fails;

    [Theory]
    [InlineData(0, "u0")]
    [InlineData(1, "u1")]
    [InlineData(2, "u2")]
    [InlineData(3, "u2")]
    [InlineData(4, "u4")]
    [InlineData(5, "u4")]
    [InlineData(6, "u6")]
    [InlineData(23, "u6")]
    public void AHold_IsInTheStepOfItsBoulders(int boulders, string step)
    {
        var hold = new Hold();
        var usage = new Dictionary<Guid, List<HoldUsageRef>>();
        if (boulders > 0)
        {
            usage[hold.Id] = [.. Enumerable.Range(0, boulders).Select(i => Boulder(i))];
        }

        var highlight = WallUsageHighlight.Of([hold], usage, failed: false);

        var chip = Assert.Single(highlight.Chips, c => c.Holds.Count > 0);
        Assert.Equal(step, chip.Key);
        Assert.Equal(boulders == 0 ? null : [boulders], chip.Numbers);
        Assert.Equal(boulders == 0, chip.StartsOff);
        Assert.Equal(boulders == 0 ? 0 : 1, highlight.Count);
        Assert.False(highlight.IsEmpty);
    }

    [Fact]
    public async Task TheHolds_AreOnThePageOnlyWhileItIsOn()
    {
        await using var copy = await OpenAsync();
        Assert.Equal(0, asked);
        Assert.Empty(Named(copy));
        Assert.Equal("One moment", Pending(copy));

        await copy.ScriptAsync("usage on", nameof(WallHighlightBar.Choose), WallUsageHighlight.Key);

        Assert.Equal(1, asked);
        Assert.Null(Pending(copy));
        Assert.Equal(EditorWall.Circle, Assert.Single(Kinds(copy)["u2"]));
        Assert.Equal("{\"u1\":[],\"u2\":[2],\"u4\":[],\"u6\":[]}", Layer(copy)["data-numbers"]);
        Assert.DoesNotContain(EditorWall.Kept, Named(copy));     // not on the photo: the update did not find it

        await copy.PressAsync("Edit hold shape");
        Assert.Equal(EditorWall.Circle, Assert.Single(Kinds(copy)["u2"]));      // a tool in the hand changes nothing
        Assert.Equal(1, asked);

        await copy.ScriptAsync("usage off", nameof(WallHighlightBar.Choose), new object?[] { null });
        Assert.Empty(Named(copy));
        Assert.Equal("One moment", Pending(copy));
    }

    [Fact]
    public async Task BouldersThatCannotBeRead_AreSaidToBeSo()
    {
        fails = true;
        await using var copy = await OpenAsync();

        await copy.ScriptAsync("usage on", nameof(WallHighlightBar.Choose), WallUsageHighlight.Key);
        Assert.Contains("could not be read", Pending(copy), StringComparison.Ordinal);

        fails = false;
        await copy.ScriptAsync("usage on again", nameof(WallHighlightBar.Choose), WallUsageHighlight.Key);
        Assert.Null(Pending(copy));
    }

    [Fact]
    public async Task ASave_ReadsTheBouldersAgain()
    {
        await using var copy = await OpenAsync();
        await copy.ScriptAsync("usage on", nameof(WallHighlightBar.Choose), WallUsageHighlight.Key);
        await copy.PressAsync("Select / Move");
        await copy.TapAsync(EditorWall.Circle);
        await copy.PressAsync("Foot");
        Assert.Equal(1, asked);

        await copy.PressAsync("Save Changes");

        Assert.Equal(2, asked);
        Assert.Equal(EditorWall.Circle, Assert.Single(Kinds(copy)["u2"]));
    }

    [Fact]
    public async Task ATappedHoldsName_StaysUnderAHighlight_OnlyWithoutATool()
    {
        await using var copy = await OpenAsync();
        await copy.TapAsync(EditorWall.Circle);
        Assert.True(InHand(copy));

        await copy.PressAsync("Select / Move");
        Assert.False(InHand(copy));                             // tapped before, not picked
    }

    [Fact]
    public async Task TheHeatMap_IsOff_UntilItsLayerIsSwitchedOn()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Layers and highlights");
        Assert.Empty(Clouds(copy));
        Assert.Equal(0, asked);

        await SwitchHeatAsync(copy, on: true);
        Assert.Single(Clouds(copy));
        Assert.Equal(1, asked);
        Assert.Contains("Heavily used (2)", copy.Page.Html, StringComparison.Ordinal);
        Assert.Empty(Named(copy));                              // the highlight's holds are not sent for it

        await copy.ScriptAsync("usage on", nameof(WallHighlightBar.Choose), WallUsageHighlight.Key);
        await copy.ScriptAsync("usage off", nameof(WallHighlightBar.Choose), new object?[] { null });
        Assert.Single(Clouds(copy));                            // it stays without the highlight

        await SwitchHeatAsync(copy, on: false);
        Assert.Empty(Clouds(copy));
        Assert.DoesNotContain("Heavily used", copy.Page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheHeatMap_SaysWhenTheBouldersCannotBeRead()
    {
        fails = true;
        await using var copy = await OpenAsync();
        await copy.PressAsync("Layers and highlights");
        await SwitchHeatAsync(copy, on: true);
        Assert.Contains("could not be read", copy.Page.Html, StringComparison.Ordinal);

        fails = false;
        await SwitchHeatAsync(copy, on: false);
        await SwitchHeatAsync(copy, on: true);
        Assert.Single(Clouds(copy));
    }

    [Fact]
    public async Task TodaysUsageView_IsLetGoWhenTheNewFaceBegins()
    {
        await using var copy = await OpenAsync(editing: false);
        await copy.PressAsync("Show which holds a boulder uses");
        await copy.GiveAsync("edit", Given(copy, editing: true));

        await copy.PressAsync("Select / Move");
        await copy.GiveAsync("look", Given(copy, editing: false));
        await copy.PressAsync("Show which holds a boulder uses");
        await copy.GiveAsync("edit again", Given(copy, editing: true));
        await copy.TapAsync(EditorWall.Circle);

        Assert.NotNull(copy.Page.Button("Foot"));      // the picked hold's options
    }

    private static HoldUsageRef Boulder(int i) => new(EditorWall.Id(0xB1 + i), $"Boulder {i}", "6B", HoldType.Normal, default, false, false);

    /// <summary>Whether the circle's name, which has to be there, is one of the hold in hand.</summary>
    private static bool InHand(PageCopy copy) =>
        Assert.Single(copy.Page.Elements, e => e.Tag == "foreignObject" && e["data-hold"] == EditorWall.Circle.ToString())["data-in-hand"] == "true";

    private static List<LiveElement> Clouds(PageCopy copy) => [.. copy.Page.Elements.Where(e => e["class"] == "usage-heat")];

    /// <summary>The last switch of the panel but one: after it comes "Holds not found again".</summary>
    private static Task SwitchHeatAsync(PageCopy copy, bool on)
    {
        var heat = copy.Page.Elements.Where(e => e.Tag == "input" && e["type"] == "checkbox" && e.Events.ContainsKey("change")).ToList()[^2];
        return copy.SetAsync("heat map", "change", e => ReferenceEquals(e, heat), on);
    }

    private static LiveElement Layer(PageCopy copy) => Assert.Single(copy.Page.Elements, e => e["class"] == "wall-dark");

    private static Dictionary<string, Guid[]> Kinds(PageCopy copy) => JsonSerializer.Deserialize<Dictionary<string, Guid[]>>(Layer(copy)["data-kinds"])!;

    private static List<Guid> Named(PageCopy copy) => [.. Kinds(copy).Where(k => k.Key.StartsWith('u')).SelectMany(k => k.Value)];

    private static string? Pending(PageCopy copy) => JsonDocument
        .Parse(Assert.Single(copy.Page.Elements, e => e["class"] == "wall-highlight")["data-highlights"]).RootElement.EnumerateArray()
        .Single(h => h.GetProperty("key").GetString() == WallUsageHighlight.Key).GetProperty("pending").GetString();

    private Dictionary<string, object?> Given(PageCopy copy, bool editing)
    {
        var given = EditorPlaces.Panel(copy, EditorWall.Panel, EditorWall.Holds());
        given[nameof(WallPhotoEditor.CanEdit)] = editing;
        given[nameof(WallPhotoEditor.ShowKeptHolds)] = false;
        given[nameof(WallPhotoEditor.OnRequestHoldUsage)] = (Func<Task<Dictionary<Guid, List<HoldUsageRef>>>>)(() =>
        {
            asked++;
            return fails
                ? throw new InvalidOperationException("no database")
                : Task.FromResult(new Dictionary<Guid, List<HoldUsageRef>> { [EditorWall.Circle] = [Boulder(0), Boulder(1)], [EditorWall.Kept] = [Boulder(0)] });
        });
        return given;
    }

    private Task<PageCopy> OpenAsync(bool editing = true) => PageCopy.OpenAsync<WallPhotoEditor>(
        copy => Given(copy, editing),
        services => services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = EditorWall.WallId.ToString() })
            .Build())));
}
