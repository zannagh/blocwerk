// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The wall's border in the wall's settings, changed in the new editor's window.</summary>
public sealed class NewFaceBorderWindowTests
{
    private const string Change = "Change the wall's border";

    private readonly List<int> changed = [];

    [Fact]
    public async Task Closed_ThereIsTheButtonOnly()
    {
        await using var copy = await OpenAsync();

        Assert.NotNull(copy.Page.Button(Change));
        Assert.Empty(NewFaceWindow.OfClass(copy, "editor-shell"));
    }

    [Fact]
    public async Task ThePress_OpensTheBorderToolAlone_WithNothingToUndoOrSave()
    {
        await using var copy = await OpenAsync();

        await copy.PressAsync(Change);

        Assert.Single(NewFaceWindow.OfClass(copy, "wall-phone"));
        var tool = Assert.Single(NewFaceWindow.OfClass(copy, "wall-tool"));
        Assert.Equal("true", tool["aria-pressed"]);
        Assert.StartsWith("Edit wall border", tool["title"], StringComparison.Ordinal);
        Assert.DoesNotContain(copy.Page.Elements, e => e["aria-label"] is "Undo" or "Redo" or "More");
        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-top-save"));
    }

    [Fact]
    public async Task Done_ClosesIt()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync(Change);

        await copy.FireAsync("done", "click", p => NewFaceWindow.Leave(p, "Done"), new MouseEventArgs());

        Assert.Empty(NewFaceWindow.OfClass(copy, "editor-shell"));
        Assert.NotNull(copy.Page.Button(Change));
    }

    [Fact]
    public async Task ANewBorder_IsHandedToTheHost()
    {
        await using var copy = await OpenAsync(border: []);
        await copy.PressAsync("Draw the wall's border");

        await copy.PressAsync("Create");

        Assert.Equal([8], changed);
    }

    [Fact]
    public async Task SomebodyWhoMayNotChangeIt_GetsTodaysView_AndNoButton()
    {
        await using var copy = await OpenAsync(canEdit: false);

        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == "btn-secondary");
        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-phone"));
        Assert.Single(NewFaceWindow.OfClass(copy, "editor-shell"));
    }

    [Fact]
    public async Task WithTheSwitchOff_TheOldEditorIsThere_AndNoButton()
    {
        await using var copy = await OpenAsync(switchOn: false);

        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == "btn-secondary");
        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-phone"));
        Assert.Single(NewFaceWindow.OfClass(copy, "editor-shell"));
    }

    private Task<PageCopy> OpenAsync(bool canEdit = true, bool switchOn = true, List<ShapePoint>? border = null) =>
        PageCopy.OpenAsync<WallBorderSetting>(
            _ => new Dictionary<string, object?>
            {
                [nameof(WallBorderSetting.WallId)] = EditorWall.WallId,
                [nameof(WallBorderSetting.WallName)] = "The Attic",
                [nameof(WallBorderSetting.Holds)] = EditorWall.Holds(),
                [nameof(WallBorderSetting.BorderPoints)] = border ?? EditorWall.Border(),
                [nameof(WallBorderSetting.CanEditShape)] = canEdit,
                [nameof(WallBorderSetting.OnBorderChanged)] =
                    EventCallback.Factory.Create<List<ShapePoint>>(this, points => changed.Add(points.Count)),
            },
            switchOn ? NewFaceWindow.SwitchOn : null);
}
