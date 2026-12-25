// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>What reaches the editor from outside in use: answers of the server, new holds of the host, keys, and the zoom of the browser.</summary>
public sealed class EditorAroundItTests : EditorCopyTests
{
    private const string Merge = "Merge two holds into one";
    private const string Split = "Split a hold in two";
    private const string Move = "Select / Move";
    private const string Save = "Save Changes";

    [Fact]
    public async Task HoldsAreMergedAndSplit_AndBothUndone()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        await copy.PressAsync(Merge);
        await copy.TapAsync(EditorWall.Outline);
        await copy.TapAsync(EditorWall.Circle);
        await copy.PressAsync("Keep ");
        await ConfirmAsync(copy, "Merge");
        await copy.PressAsync("Undo");
        await copy.PressAsync(Split);
        await copy.TapAsync(EditorWall.Outline);
        await copy.ScriptAsync("draw the cut", nameof(WallPhotoEditor.OnSplitStroke), new[] { 0.45, 0.45 }, new[] { 0.3, 0.4 });
        await copy.PressAsync("Uses the green part");
        await ConfirmAsync(copy, "Split");
        await copy.PressAsync("Undo");
        copy.AssertMatches("use-merge-split-undo");
    }

    [Fact]
    public async Task TheHostGivesNewHolds_AndAnotherPanel()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        await copy.PressAsync(Move);
        await copy.TapAsync(EditorWall.Circle);
        await MoveAsync(copy, EditorWall.Circle);
        await copy.PressAsync(Save);

        // As the page does after a save: the same panel, read anew. One hold is gone, one is there with an id of its own.
        var saved = EditorWall.Holds();
        saved.RemoveAll(h => h.Id == EditorWall.Plain);
        saved.Add(new Hold { Id = EditorWall.Id(0x30), WallId = EditorWall.WallId, WallPanelId = EditorWall.Panel, X = 0.9, Y = 0.88, Radius = 0.021, Generation = 2 });
        await copy.GiveAsync("the panel as it was saved", EditorPlaces.Panel(copy, EditorWall.Panel, saved));
        await copy.TapAsync(EditorWall.Id(0x30), "the hold with a new id");
        await MoveAsync(copy, EditorWall.Id(0x30));
        await copy.GiveAsync("another panel, with the move not saved", EditorPlaces.Panel(copy, EditorWall.NextPanel, [.. EditorWall.Holds().Take(3)]));
        await copy.TapAsync(EditorWall.Foot);
        await MoveAsync(copy, EditorWall.Foot);
        await copy.PressAsync(Save);
        copy.AssertMatches("use-new-holds-and-another-panel");
    }

    [Fact]
    public async Task KeysArePressed_AndThePageIsLeft()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        foreach (var key in new[] { "p", "3", "]", "[" })
        {
            await copy.KeyAsync(key);
        }

        await copy.TapAsync(EditorWall.Foot);
        await copy.KeyAsync("s");
        await copy.KeyAsync("2");
        await copy.KeyAsync("n");
        await copy.TapAsync(EditorWall.Outline);
        await copy.KeyAsync("Escape");
        await copy.KeyAsync("l");
        await copy.KeyAsync("i");
        await copy.KeyAsync("+");
        await copy.KeyAsync("0");
        await copy.KeyAsync("ctrl+s");
        await copy.CloseAsync();
        copy.AssertMatches("use-keys");
    }

    [Fact]
    public async Task ThePhotoIsZoomed()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        await ZoomAsync(copy, 4);
        await copy.PressAsync("Edit hold shape");
        await copy.TapAsync(EditorWall.Outline);
        await ZoomAsync(copy, 12);
        await copy.PressAsync("Tilt hold shape");
        await copy.TapAsync(EditorWall.Outline);
        await ZoomAsync(copy, 1);
        copy.AssertMatches("use-zoom");
    }

    [Fact]
    public async Task TrainingLabelsAreSaved()
    {
        await using var copy = await EditorPlaces.TrainingAsync(OldFace.SwitchOn);
        await copy.PressAsync("Paint colour");
        await copy.PressAsync("Red");
        await copy.TapAsync(EditorWall.Outline);
        await copy.PressAsync("Delete hold");
        await copy.TapAsync(EditorWall.Foot);
        await copy.PressAsync(Save);
        copy.AssertMatches("use-training-labels-save");
    }

    // Not the tool of the same name on the bar.
    private static Task ConfirmAsync(PageCopy copy, string label) => copy.FireAsync(
        $"confirm \"{label}\"", "click", p => p.Find("click", e => e["class"].StartsWith("opt-btn", StringComparison.Ordinal) && e.Text == label), new MouseEventArgs { Detail = 1 });

    private static Task ZoomAsync(PageCopy copy, double zoom) =>
        copy.ScriptAsync(FormattableString.Invariant($"zoom to {zoom}"), nameof(ViewportZoomState.SetZoomFromJs), zoom);

    private static Task MoveAsync(PageCopy copy, Guid hold) =>
        copy.CallAsync<WallPhotoEditor>("drag a hold", e => Task.FromResult($"{e.CommitHoldMove(hold.ToString(), 0.02, 0.03)}"));
}
