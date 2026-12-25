// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The small touch-up bar in each of the five steps of a wall update that has it: every tool, with a hold tapped.</summary>
public sealed class TouchupBarTests : EditorCopyTests
{
    // With their dash: a step has buttons of its own that begin alike.
    private static readonly string[] Tools = ["Add hold —", "Select / Move —", "Pipette —", "Delete hold —"];

    [Fact]
    public async Task TouchUp()
    {
        await using var copy = await TouchupBarPlaces.TouchUpAsync(OldFace.SwitchOn);
        await EveryToolAsync(copy);
        copy.AssertMatches("bar-touch-up");
    }

    [Fact]
    public async Task Carryover()
    {
        await using var copy = await TouchupBarPlaces.CarryoverAsync(OldFace.SwitchOn);
        await EveryToolAsync(copy);
        copy.AssertMatches("bar-carryover");
    }

    [Fact]
    public async Task CarryoverOneByOne()
    {
        await using var copy = await TouchupBarPlaces.CarryoverOneByOneAsync(OldFace.SwitchOn);
        await EveryToolAsync(copy);
        copy.AssertMatches("bar-carryover-one-by-one");
    }

    [Fact]
    public async Task ConfirmTheMatches()
    {
        await using var copy = await TouchupBarPlaces.ConfirmTheMatchesAsync(OldFace.SwitchOn);
        await EveryToolAsync(copy);
        copy.AssertMatches("bar-confirm-the-matches");
    }

    [Fact]
    public async Task Overlaps()
    {
        await using var copy = await TouchupBarPlaces.OverlapsAsync(OldFace.SwitchOn);
        await EveryToolAsync(copy);
        copy.AssertMatches("bar-overlaps");
    }

    private static async Task EveryToolAsync(PageCopy copy)
    {
        foreach (var tool in Tools)
        {
            await copy.PressAsync(tool);
            await copy.FireAsync(
                tool == Tools[0] ? "tap the new photo" : "tap a hold on it",
                "click",
                p => p.Elements.Last(e => e.Events.ContainsKey("click") && e.Tag == (tool == Tools[0] ? "svg" : "circle")),
                new MouseEventArgs { Detail = 1, ClientX = 500, ClientY = 500 });
            await copy.PressAsync(tool);
        }

        await copy.SetAsync("drag the size of new holds", "input", e => e["type"] == "range", "60");
        await copy.SetAsync("let it go", "change", e => e["type"] == "range", "60");
        await copy.PressAsync(Tools[1]);
        await copy.FireAsync(
            "pick a hold", "click", p => p.Elements.Last(e => e.Events.ContainsKey("click") && e.Tag == "circle"), new MouseEventArgs { Detail = 1 });
        await copy.SetAsync("drag its size", "input", e => e["type"] == "range", "45");
        await copy.SetAsync("let its size go", "change", e => e["type"] == "range", "45");
    }
}
