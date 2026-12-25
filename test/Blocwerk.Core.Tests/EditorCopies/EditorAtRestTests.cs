// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>Each of the editor's five places as it opens, then every button of its bar with a hold picked for it.</summary>
public sealed class EditorAtRestTests : EditorCopyTests
{
    // Tools that need more than one hold, or another kind than an ordinary one.
    private static readonly Dictionary<string, Guid[]> Picks = new()
    {
        ["Make a virtual hold actual"] = [EditorWall.Virtual, EditorWall.Circle],
        ["Join duplicate virtual holds"] = [EditorWall.Virtual, EditorWall.SecondVirtual],
        ["Merge two holds into one"] = [EditorWall.Outline, EditorWall.Circle],
        ["Pull direction"] = [EditorWall.Pinch],
    };

    [Fact]
    public async Task APanel()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);
        await EveryButtonAsync(copy);
        copy.AssertMatches("rest-panel");
    }

    [Fact]
    public async Task ASinglePhoto_Edited()
    {
        await using var copy = await EditorPlaces.SinglePhotoAsync(editing: true, admin: true, more: OldFace.SwitchOn);
        await EveryButtonAsync(copy);
        copy.AssertMatches("rest-single-photo-edited");
    }

    [Theory]
    [InlineData("rest-single-photo-looked-at", false, null)]
    [InlineData("rest-single-photo-looked-at-by-an-admin", true, null)]
    [InlineData("rest-single-photo-by-share-link", false, "share-token")]
    public async Task ASinglePhoto_LookedAt(string name, bool admin, string? shareToken)
    {
        await using var copy = await EditorPlaces.SinglePhotoAsync(editing: false, admin, shareToken);
        await copy.TapAsync(EditorWall.Circle);
        await EveryButtonAsync(copy);
        copy.AssertMatches(name);
    }

    [Fact]
    public async Task TheBorderOnly()
    {
        await using var copy = await EditorPlaces.BorderOnlyAsync(OldFace.SwitchOn);
        await copy.FireAsync(
            "press the first point of the border", "mousedown", p => p.Find("mousedown", e => e.Tag == "circle"), new MouseEventArgs());
        await copy.FireAsync(
            "drag it", "pointermove", p => p.Find("pointermove", e => e.Tag == "svg"), new PointerEventArgs { ClientX = 100, ClientY = 120 });
        await copy.FireAsync("let it go", "pointerup", p => p.Find("pointerup", e => e.Tag == "svg"), new PointerEventArgs());
        await copy.PressAsync("Remove");
        await copy.PressAsync("Create");
        await copy.PressAsync("Show wall border");
        copy.AssertMatches("rest-border-only");
    }

    [Fact]
    public async Task OneShapeOfAnUpdate()
    {
        await using var copy = await EditorPlaces.AdjustShapeAsync(OldFace.SwitchOn);
        await copy.PressAsync("Add a point");
        await copy.PressAsync("Save shape");
        await copy.PressAsync("Cancel");
        await EveryButtonAsync(copy);
        copy.AssertMatches("rest-one-shape");
    }

    [Fact]
    public async Task TrainingLabels()
    {
        await using var copy = await EditorPlaces.TrainingAsync(OldFace.SwitchOn);
        await EveryButtonAsync(copy, holdsPerTool: 1);
        copy.AssertMatches("rest-training-labels");
    }

    private static async Task EveryButtonAsync(PageCopy copy, int holdsPerTool = 2)
    {
        foreach (var button in copy.Page.Elements.Where(e => e["class"].StartsWith("tb-btn", StringComparison.Ordinal)).ToList())
        {
            var title = button["title"];
            var picks = Picks.FirstOrDefault(p => title.StartsWith(p.Key, StringComparison.Ordinal)).Value ?? [EditorWall.Outline];
            await copy.PressAsync(title);
            if (button["class"].Contains("tb-command", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var hold in picks.Take(holdsPerTool).Where(id => copy.Page.Find("click", e => e["data-hold"] == id.ToString()) is not null))
            {
                await copy.TapAsync(hold);
            }

            await copy.PressAsync(title);
            await copy.PressIfThereAsync("Discard");
        }
    }
}
