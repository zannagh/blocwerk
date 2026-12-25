// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>Fixed rows of steps in the editor of a panel: what the page shows after each, and what a save sends.</summary>
public sealed class EditorInUseTests : EditorCopyTests
{
    private const string Move = "Select / Move";
    private const string Shape = "Edit hold shape";
    private const string Save = "Save Changes";

    [Fact]
    public async Task HoldsAreAddedMovedPaintedAndSaved()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        await copy.PressAsync("Add hold");
        await copy.PressAsync("Foot");
        await copy.FireAsync(
            "tap the photo", "click", p => p.Find("click", e => e.Tag == "svg" && e["class"] == "hold-overlay"), new MouseEventArgs { ClientX = 250, ClientY = 400 });
        await copy.PressAsync(Move);
        await copy.TapAsync(EditorWall.Pocket);
        await MoveAsync(copy, EditorWall.Pocket, 0.05, -0.02);
        await SelectAsync(copy, "Jug", "Grip type to jug");
        await SelectAsync(copy, "Wood", "material to wood");
        await copy.PressAsync("Paint colour");
        await copy.PressAsync("Red");
        await copy.TapAsync(EditorWall.Foot);
        await copy.PressAsync("Name hold");
        await copy.TapAsync(EditorWall.Outline);
        await copy.SetAsync("type a name", "input", e => e["placeholder"] == "Hold name...", "Big blue");
        await copy.PressAsync("OK");
        await copy.PressAsync(Save);
        copy.AssertMatches("use-add-move-paint-save");
    }

    [Fact]
    public async Task OutlinesAreChangedAndSaved()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        await copy.PressAsync(Shape);
        await copy.TapAsync(EditorWall.Pocket);
        await ShapeAsync(copy, "drag a point", EditorWall.Pocket, EditorWall.Octagon(0.05), smooth: false);
        await ShapeAsync(copy, "draw an outline that crosses itself", EditorWall.Pocket, [.. EditorWall.Octagon(0.05).OrderBy(p => p.Dx)], smooth: false);
        await copy.PressAsync("Add a point");
        await copy.PressAsync("Remove a point");
        await copy.TapAsync(EditorWall.Outline);
        await copy.SetAsync("make it smooth", "change", e => e["type"] == "checkbox", true);
        await copy.PressAsync("Eraser");
        await copy.PressAsync("Brush");
        await copy.PressAsync("Tilt hold shape");
        await copy.TapAsync(EditorWall.New);
        await copy.FireAsync(
            "press the tilt handle", "mousedown", p => p.Find("mousedown", e => e["title"] == "Drag to tilt polygon" || e["fill"] == "#9b59ff"), new MouseEventArgs { ClientX = 780, ClientY = 560 });
        await copy.FireAsync("drag it", "pointermove", p => p.Find("pointermove", e => e.Tag == "svg"), new PointerEventArgs { ClientX = 800, ClientY = 570 });
        await copy.FireAsync("let it go", "pointerup", p => p.Find("pointerup", e => e.Tag == "svg"), new PointerEventArgs { ClientX = 800, ClientY = 570 });
        await copy.PressAsync(Move);
        await copy.TapAsync(EditorWall.Outline);
        await copy.PressAsync("Replace this hold's outline");
        await copy.PressAsync(Save);
        copy.AssertMatches("use-outlines-save");
    }

    [Fact]
    public async Task DiscardBringsEverythingBack()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        await copy.PressAsync("Paint colour");
        await copy.TapAsync(EditorWall.Outline);
        await copy.PressAsync("Delete hold");
        await copy.TapAsync(EditorWall.Plain);
        await copy.TapAsync(EditorWall.Circle, "hold that boulders use");
        await copy.PressAsync("Delete on save");
        await copy.PressAsync(Move);
        await MoveAsync(copy, EditorWall.Stacked, 0.1, 0.1);
        await copy.PressAsync("Discard");
        copy.AssertMatches("use-discard");
    }

    [Fact]
    public async Task StackPullPipetteAndDeleteAreSaved()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        await copy.PressAsync(Move);
        await copy.TapAsync(EditorWall.Changed);
        await copy.PressAsync("Say that this hold is mounted ON another hold");
        await copy.TapAsync(EditorWall.New);
        await copy.TapAsync(EditorWall.Stacked);
        await copy.PressAsync("This hold is on the wall itself");
        await copy.PressAsync("Pull direction");
        await copy.TapAsync(EditorWall.Circle);
        await copy.TapAsync(EditorWall.Foot, "another hold, as the direction");
        await copy.CallAsync<WallPhotoEditor>(
            "drag from a hold's dot", async e => $"{await e.CommitPullDrag(EditorWall.New.ToString(), 0.03, 0.04)}");
        await copy.PressAsync("Pipette");
        await copy.PressAsync("Colour");
        await copy.TapAsync(EditorWall.Circle);
        await copy.TapAsync(EditorWall.Plain);
        await copy.PressAsync("Delete hold");
        await copy.TapAsync(EditorWall.Foot);
        await copy.PressAsync(Save);
        copy.AssertMatches("use-stack-pull-pipette-delete-save");
    }

    [Fact]
    public async Task ADeploySavesWhatIsPending()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        await copy.PressAsync(Move);
        await MoveAsync(copy, EditorWall.Circle, 0.02, 0.03);
        await copy.PressAsync("Delete hold");
        await copy.TapAsync(EditorWall.Plain);
        await copy.CallAsync<WallPhotoEditor>("save before a deploy", async e =>
        {
            var result = await e.FlushForDeployAsync();
            return $"{result.Outcome}, deletes kept: {result.KeepDeleted.Count}, marks kept: {result.KeepMarked.Count}, "
                + $"retired: {string.Join(' ', result.Retired)}, flagged: {string.Join(' ', result.FlaggedForReview)}";
        });
        await copy.CallAsync<WallPhotoEditor>("save before a deploy again", async e => $"{(await e.FlushForDeployAsync()).Outcome}");
        copy.AssertMatches("use-deploy");
    }

    [Fact]
    public async Task TheWallToolsAskAndAct()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        await copy.PressAsync("Mark a hold changed");
        await copy.TapAsync(EditorWall.Circle);
        await copy.PressAsync("Mark changed");
        await copy.PressAsync("Mark a hold unchanged");
        await copy.TapAsync(EditorWall.Changed);
        await copy.PressAsync("Restore its boulders");
        await copy.PressAsync("Make a virtual hold actual");
        await copy.TapAsync(EditorWall.Virtual);
        await copy.TapAsync(EditorWall.New);
        await copy.PressAsync("Confirm merge");
        await copy.PressAsync("Join duplicate virtual holds");
        await copy.TapAsync(EditorWall.Virtual);
        await copy.TapAsync(EditorWall.SecondVirtual);
        await copy.PressAsync("Confirm join");
        await copy.PressAsync("Split a hold in two");
        await copy.TapAsync(EditorWall.Outline);
        await copy.CallAsync<WallPhotoEditor>("draw the cut", async e =>
        {
            await e.OnSplitStroke([0.45, 0.45], [0.3, 0.4]);
            return "drawn";
        });
        copy.AssertMatches("use-wall-tools");
    }

    private static Task MoveAsync(PageCopy copy, Guid hold, double dx, double dy) =>
        copy.CallAsync<WallPhotoEditor>("drag a hold", e => Task.FromResult($"{e.CommitHoldMove(hold.ToString(), dx, dy)}"));

    private static Task ShapeAsync(PageCopy copy, string step, Guid hold, List<ShapePoint> points, bool smooth) =>
        copy.CallAsync<WallPhotoEditor>(
            step, e => Task.FromResult($"{e.CommitShapeEdit(hold.ToString(), "drag", [.. points.SelectMany(p => new[] { p.Dx, p.Dy })], smooth)}"));

    // The list that offers this choice.
    private static Task SelectAsync(PageCopy copy, string choice, string step) =>
        copy.SetAsync("set " + step, "change", e => e.Tag == "select" && e.Inner.Contains($"\"{choice}\"", StringComparison.Ordinal), choice);
}
