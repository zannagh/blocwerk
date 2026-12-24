// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The new face's highlight "Changes" and its layers, as far as the server has a part in them.</summary>
public sealed class NewFaceHighlightTests
{
    [Fact]
    public async Task ThePage_SaysWhichHoldIsOfWhichKind()
    {
        await using var copy = await OpenAsync();

        var kinds = JsonSerializer.Deserialize<Dictionary<string, Guid[]>>(Only(copy, "wall-dark")["data-kinds"])!;
        Assert.Equal(EditorWall.New, Assert.Single(kinds["new"]));
        Assert.Equal(EditorWall.Outline, Assert.Single(kinds["moved"]));
        Assert.Equal(EditorWall.Changed, Assert.Single(kinds["changed"]));
        Assert.Equal(EditorWall.Kept, Assert.Single(kinds["lost"]));
        Assert.Equal(["new", "moved", "changed", "lost"], copy.Page.Elements.Select(e => e["data-only"]).Where(key => kinds.ContainsKey(key) && kinds[key].Length > 0));
        Assert.Contains("Moved 6 cm", Only(copy, "wall-highlight")["data-notes"], StringComparison.Ordinal);
        Assert.DoesNotContain("var(--status-review)", copy.Page.Html, StringComparison.Ordinal);     // today's rings and their legend
    }

    [Fact]
    public async Task ThePage_SaysHowAChipIsMarked_AndWhatTheWalkSaysOfIt()
    {
        await using var copy = await OpenAsync();

        var looks = JsonDocument.Parse(Only(copy, "wall-dark")["data-looks"]).RootElement;
        var highlight = JsonDocument.Parse(Only(copy, "wall-highlight")["data-highlights"]).RootElement.EnumerateArray().First();
        Assert.Equal(("changes", "Changes", "changed"), (Text(highlight, "key"), Text(highlight, "name"), Text(highlight, "word")));
        var chips = highlight.GetProperty("chips").EnumerateArray().ToList();
        Assert.Equal(["new", "moved", "changed", "lost"], chips.Select(c => Text(c, "key")));
        Assert.Equal(("not found", "Not found by the last update"), (Text(chips[3], "word"), Text(chips[3], "says")));

        // Colour is never alone: each has a line and a sign of its own.
        var marks = chips.Select(c => looks.GetProperty(Text(c, "key"))).ToList();
        Assert.Equal(4, marks.Select(m => Text(m, "color")).Distinct().Count());
        Assert.Equal(4, marks.Select(m => m.GetProperty("dash").GetRawText()).Distinct().Count());
        Assert.Equal(4, marks.Select(m => Text(m, "sign")).Distinct().Count());
    }

    [Fact]
    public void MissingDetails_NameAHoldOnce_AndTheGripTypeWaitsForItsChip()
    {
        var bare = new Hold { Category = HoldCategory.Hand };
        var gripless = new Hold { Category = HoldCategory.Hand, Color = "red" };
        var foot = new Hold { Category = HoldCategory.Foot, Color = "red" };
        var done = new Hold { Category = HoldCategory.Hand, Color = "red", HandType = HoldHandType.Jug };

        var on = WallDetailsHighlights.Missing([bare, gripless, foot, done], isOn: true);
        Assert.Equal([bare.Id], on.Chips[0].Holds);
        Assert.Equal([gripless.Id], on.Chips[1].Holds);
        Assert.Equal([false, true], on.Chips.Select(c => c.StartsOff));

        var off = WallDetailsHighlights.Missing([gripless, foot, done], isOn: false);
        Assert.All(off.Chips, c => Assert.Empty(c.Holds));
        Assert.Equal((0, false), (off.Count, off.IsEmpty));       // nothing without a colour, but a chip to press
        Assert.True(WallDetailsHighlights.Missing([foot, done], isOn: false).IsEmpty);
    }

    [Fact]
    public async Task ASuggestedColour_IsKeptOnTheCard_AndLeavesTheHighlight()
    {
        await using var copy = await OpenAsync(holds =>
        {
            var hold = holds.Single(h => h.Id == EditorWall.Changed);
            (hold.Color, hold.ProposedColor) = ("red", "red");
        }, phone: true);
        await copy.ScriptAsync("suggested on", nameof(WallHighlightBar.Choose), WallDetailsHighlights.SuggestedKey);
        Assert.Contains(EditorWall.Changed, Kind(copy, "sc"));
        Assert.Contains("Suggested: Red", Only(copy, "wall-highlight")["data-notes"], StringComparison.Ordinal);

        await copy.ScriptAsync("walk", nameof(WallHighlightBar.WalkTo), EditorWall.Changed.ToString());
        Assert.Contains("Suggested:", Only(copy, "wall-hold-suggested").Text, StringComparison.Ordinal);
        await copy.PressAsync("Keep");

        Assert.DoesNotContain(EditorWall.Changed, Kind(copy, "sc"));
        Assert.Contains("Colour:", Only(copy, "wall-hold-suggested").Text, StringComparison.Ordinal);     // the way back: another one can be chosen
    }

    [Fact]
    public async Task AHoldNotFound_IsPutAside_UntilTheLayerShowsIt()
    {
        await using var copy = await OpenAsync();
        Assert.Equal("true", NotFound(copy)["data-aside"]);

        await copy.PressAsync("Layers and highlights");
        await copy.SetAsync("show the holds not found", "change", e => e.Tag == "input" && e["type"] == "checkbox" && IsLast(copy, e), true);

        Assert.Equal(string.Empty, NotFound(copy)["data-aside"]);
    }

    [Fact]
    public async Task AHoldNotFound_StaysWhileItIsInHand_AndShowsThatItGoes()
    {
        await using var copy = await OpenAsync();
        await copy.ScriptAsync("walk", nameof(WallHighlightBar.WalkTo), EditorWall.Kept.ToString());
        Assert.Equal("#ffffff", NotFound(copy)["stroke"]);
        Assert.Equal(string.Empty, NotFound(copy)["data-aside"]);

        await copy.ScriptAsync("walk", nameof(WallHighlightBar.WalkTo), EditorWall.Changed.ToString());
        Assert.Equal("true", NotFound(copy)["data-aside"]);

        await copy.PressAsync("Delete hold");
        Assert.Equal("fill", NotFound(copy)["pointer-events"]);
        await copy.TapAsync(EditorWall.Kept);
        Assert.Equal("0.5 0.35", NotFound(copy)["stroke-dasharray"]);
        Assert.Equal(string.Empty, NotFound(copy)["data-aside"]);
    }

    [Fact]
    public async Task AStepOfTheWalk_SelectsTheHold()
    {
        await using var copy = await OpenAsync();

        await copy.ScriptAsync("walk", nameof(WallHighlightBar.WalkTo), EditorWall.Changed.ToString());

        Assert.Equal("#ffffff", copy.Page.Find("click", e => e["data-hold"] == EditorWall.Changed.ToString())!["stroke"]);
        Assert.NotNull(copy.Page.Button("Changed ✓"));
    }

    private static bool IsLast(PageCopy copy, LiveElement element) =>
        ReferenceEquals(element, copy.Page.Elements.Last(e => e.Tag == "input" && e["type"] == "checkbox" && e.Events.ContainsKey("change")));

    private static string Text(JsonElement element, string name) => element.GetProperty(name).GetString()!;

    private static Guid[] Kind(PageCopy copy, string chip) => JsonSerializer.Deserialize<Dictionary<string, Guid[]>>(Only(copy, "wall-dark")["data-kinds"])![chip];

    private static LiveElement NotFound(PageCopy copy) => copy.Page.Find("click", e => e["data-hold"] == EditorWall.Kept.ToString())!;

    private static LiveElement Only(PageCopy copy, string cssClass) => Assert.Single(copy.Page.Elements, e => e["class"] == cssClass);

    private static Task<PageCopy> OpenAsync(Action<List<Hold>>? change = null, bool phone = false) => PageCopy.OpenAsync<WallPhotoEditor>(
        copy =>
        {
            var holds = EditorWall.Holds();
            holds.Single(h => h.Id == EditorWall.Outline).NeedsReview = true;
            change?.Invoke(holds);
            var given = EditorPlaces.Panel(copy, EditorWall.Panel, holds);
            given[nameof(WallPhotoEditor.ShowKeptHolds)] = false;
            if (phone)
            {
                given[nameof(WallPhotoEditor.Page)] = new WallEditorPage(1, 1, false, copy.Host("Close"), copy.Host<int>("Step"), default);
            }

            given[nameof(WallPhotoEditor.OnRequestHoldUsage)] = (Func<Task<Dictionary<Guid, List<HoldUsageRef>>>>)(() =>
                Task.FromResult(new Dictionary<Guid, List<HoldUsageRef>> { [EditorWall.Kept] = [new(EditorWall.Id(0xB1), "Morning Light", "6B", HoldType.Normal, default, false, false)] }));
            given[nameof(WallPhotoEditor.HoldMoves)] = new Dictionary<Guid, CarriedMove?>
            {
                [EditorWall.Outline] = new(60, null, HoldMoveOutcome.Kept),
                [EditorWall.Circle] = new(300, null, HoldMoveOutcome.Suspected),
            };
            return given;
        },
        services => services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = EditorWall.WallId.ToString() })
            .Build())));
}
