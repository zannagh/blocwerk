// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>One outline of an update, adjusted in the new editor's window.</summary>
public sealed class NewFaceWindowTests
{
    private readonly List<List<ShapePoint>> saved = [];
    private int cancelled;

    [Fact]
    public async Task TheWindow_IsForOneTask_WithItsTwoToolsSideBySide()
    {
        await using var copy = await OpenAsync();

        var shell = Assert.Single(NewFaceWindow.OfClass(copy, "wall-phone"));
        Assert.Contains("is-one-task", shell["class"].Split(' '));
        var tools = NewFaceWindow.OfClass(copy, "wall-tool");
        Assert.Equal(["Edit shape", "Tilt"], tools.Select(t => t.Text));
        Assert.Equal(["true", "false"], tools.Select(t => t["aria-pressed"]));
        Assert.All(tools, t => Assert.False(t.Attributes.ContainsKey("aria-expanded")));
    }

    [Fact]
    public async Task EachTool_HasTheHoldAtOnce_AndASecondPressChangesNothing()
    {
        await using var copy = await OpenAsync();

        await PressAsync(copy, "Tilt");
        Assert.Contains(NewFaceWindow.OfClass(copy, "option-hint"), e => e.Text == "Drag the violet handle to tilt the outline.");
        Assert.Empty(NewFaceWindow.OfClass(copy, "shape-edit"));
        Assert.NotNull(copy.Page.Button("Reset shape"));

        await PressAsync(copy, "Edit shape");
        await PressAsync(copy, "Edit shape");
        Assert.Equal("true", NewFaceWindow.OfClass(copy, "wall-tool")[0]["aria-pressed"]);
        Assert.Equal(EditorWall.Outline.ToString(), Assert.Single(NewFaceWindow.OfClass(copy, "shape-edit"))["data-shape-hold"]);
    }

    [Fact]
    public async Task TheTopRow_SaysCancelAndSaveShape_AndNothingIsHighlighted()
    {
        await using var copy = await OpenAsync();

        Assert.Single(copy.Page.Elements, e => e.Tag == "button" && e["aria-label"] == "Cancel");
        Assert.NotNull(NewFaceWindow.Leave(copy.Page, "Cancel"));
        var save = Assert.Single(NewFaceWindow.OfClass(copy, "wall-top-save"));
        Assert.Equal("Save shape", save.Text);
        Assert.False(save.Attributes.ContainsKey("disabled"));
        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-highlight"));
        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-dark"));
        Assert.DoesNotContain(copy.Page.Elements, e => e["aria-label"] == "Layers and highlights");
    }

    [Fact]
    public async Task SaveShape_HandsTheOutlineOver_ThoughNothingWasChanged()
    {
        await using var copy = await OpenAsync();

        await copy.FireAsync("save", "click", p => p.Find("click", e => e["class"] == "wall-top-save"), new MouseEventArgs());

        var outline = Assert.Single(saved);
        var expected = EditorWall.Octagon(0.03);
        Assert.Equal(expected.Count, outline.Count);
        Assert.All(expected.Zip(outline), pair =>
        {
            Assert.Equal(pair.First.Dx, pair.Second.Dx, 6);
            Assert.Equal(pair.First.Dy, pair.Second.Dy, 6);
        });
        Assert.Equal(0, cancelled);
    }

    [Fact]
    public async Task Cancel_Cancels()
    {
        await using var copy = await OpenAsync();

        await copy.FireAsync("cancel", "click", p => NewFaceWindow.Leave(p, "Cancel"), new MouseEventArgs());

        Assert.Equal(1, cancelled);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task Escape_ClosesTheMenuFirst_AndThenCancels()
    {
        await using var copy = await OpenAsync();
        await OpenMoreAsync(copy);
        Assert.Single(NewFaceWindow.OfClass(copy, "wall-sheet"));

        await EscapeAsync(copy);
        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-sheet"));
        Assert.Equal(0, cancelled);

        await EscapeAsync(copy);
        Assert.Equal(1, cancelled);
    }

    // On a phone the script says yes to the screen: the editor then picks Select, but not for one task.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItOpens_WithTheShapeTool_OnItsHold(bool phone)
    {
        await using var copy = await OpenAsync(phone);

        Assert.Contains(NewFaceWindow.OfClass(copy, "option-hint"), e => e.Text == "Drag the points, or draw with Brush and Eraser.");
        Assert.Equal(EditorWall.Outline.ToString(), Assert.Single(NewFaceWindow.OfClass(copy, "shape-edit"))["data-shape-hold"]);
    }

    private static Task PressAsync(PageCopy copy, string tool) => copy.FireAsync(
        "press " + tool, "toolpress", p => p.Find("toolpress", e => e["class"] == "wall-tool" && e.Text == tool), new ToolPressEventArgs { WasOn = true });

    private static Task OpenMoreAsync(PageCopy copy) => copy.FireAsync(
        "open More", "click", p => p.Find("click", e => e["aria-label"] == "More"), new MouseEventArgs());

    private static Task EscapeAsync(PageCopy copy) => copy.FireAsync(
        "press Escape", "keydown", p => p.Find("keydown", e => e["class"] == "shape-adjust-overlay"), new KeyboardEventArgs { Key = "Escape" });

    private Task<PageCopy> OpenAsync(bool phone = false) => PageCopy.OpenAsync<ShapeAdjustOverlay>(
        _ => new Dictionary<string, object?>
        {
            [nameof(ShapeAdjustOverlay.WallId)] = EditorWall.WallId,
            [nameof(ShapeAdjustOverlay.PhotoUrl)] = "/staged-photo",
            [nameof(ShapeAdjustOverlay.Proposal)] = new ShapeProposalInfo(
                EditorWall.Outline, EditorWall.Panel, 0, 0, 0.45, 0.35, 0.021, default, default, 0.8, 1000, 1000, EditorWall.Octagon(0.03), null, null, default, null),
            [nameof(ShapeAdjustOverlay.OnSave)] = EventCallback.Factory.Create<List<ShapePoint>>(this, points => saved.Add(points)),
            [nameof(ShapeAdjustOverlay.OnCancel)] = EventCallback.Factory.Create(this, () => cancelled++),
        },
        NewFaceWindow.SwitchOn,
        phone);
}
