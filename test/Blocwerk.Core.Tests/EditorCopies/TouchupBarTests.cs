// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The small touch-up bar in each of the five steps of a wall update that has it: every tool, with a hold tapped.</summary>
public sealed class TouchupBarTests : EditorCopyTests
{
    private const int NewHolds = 0x20;

    // With their dash: a step has buttons of its own that begin alike.
    private static readonly string[] Tools = ["Add hold —", "Select / Move —", "Pipette —", "Delete hold —"];

    private static readonly Guid FirstNew = EditorWall.PanelHolds(NewHolds)[0].Id;

    [Fact]
    public async Task TouchUp()
    {
        await using var copy = await PageCopy.OpenAsync<TouchupStep>(
            _ => new Dictionary<string, object?> { [nameof(TouchupStep.WallId)] = EditorWall.WallId, [nameof(TouchupStep.Session)] = Session() }, WithPanels);
        await EveryToolAsync(copy);
        copy.AssertMatches("bar-touch-up");
    }

    [Fact]
    public async Task Carryover()
    {
        await using var copy = await PageCopy.OpenAsync<CarryoverReview>(
            _ => new Dictionary<string, object?> { [nameof(CarryoverReview.WallId)] = EditorWall.WallId, [nameof(CarryoverReview.Session)] = Session() }, WithPanels);
        await EveryToolAsync(copy);
        copy.AssertMatches("bar-carryover");
    }

    [Fact]
    public async Task CarryoverOneByOne()
    {
        await using var copy = await PageCopy.OpenAsync<CarryoverStepper>(copy => new Dictionary<string, object?>
        {
            [nameof(CarryoverStepper.WallId)] = EditorWall.WallId,
            [nameof(CarryoverStepper.CenterPanelId)] = EditorWall.Panel,
            [nameof(CarryoverStepper.Mode)] = CarryReviewMode.Carried,
            [nameof(CarryoverStepper.Items)] = new List<CarryReviewItem> { new(EditorWall.Circle, FirstNew), new(EditorWall.Foot, null) },
            [nameof(CarryoverStepper.OldHolds)] = EditorWall.PanelHolds(),
            [nameof(CarryoverStepper.NewHolds)] = EditorWall.PanelHolds(NewHolds),
            [nameof(CarryoverStepper.AddStagedHold)] = Add(copy),
            [nameof(CarryoverStepper.OnHoldGeometryChanged)] = copy.Host<PanelImageView.HoldGeometry>("OnHoldGeometryChanged", g => PlainText.Of(g)),
            [nameof(CarryoverStepper.OnDeleteHold)] = copy.Host<Guid>("OnDeleteHold"),
        });
        await EveryToolAsync(copy);
        copy.AssertMatches("bar-carryover-one-by-one");
    }

    [Fact]
    public async Task ConfirmTheMatches()
    {
        await using var copy = await PageCopy.OpenAsync<CrossGenLinkTool>(copy => new Dictionary<string, object?>
        {
            [nameof(CrossGenLinkTool.WallId)] = EditorWall.WallId,
            [nameof(CrossGenLinkTool.CenterPanelId)] = EditorWall.Panel,
            [nameof(CrossGenLinkTool.OldHolds)] = EditorWall.PanelHolds(),
            [nameof(CrossGenLinkTool.NewHolds)] = EditorWall.PanelHolds(NewHolds),
            [nameof(CrossGenLinkTool.Links)] = new Dictionary<Guid, Guid> { [EditorWall.Circle] = FirstNew },
            [nameof(CrossGenLinkTool.AttentionOldIds)] = new List<Guid> { EditorWall.Foot },
            [nameof(CrossGenLinkTool.AddStagedHold)] = Add(copy),
            [nameof(CrossGenLinkTool.OnHoldGeometryChanged)] = copy.Host<PanelImageView.HoldGeometry>("OnHoldGeometryChanged", g => PlainText.Of(g)),
            [nameof(CrossGenLinkTool.OnDeleteHold)] = copy.Host<Guid>("OnDeleteHold"),
        });
        await EveryToolAsync(copy);
        copy.AssertMatches("bar-confirm-the-matches");
    }

    [Fact]
    public async Task Overlaps()
    {
        await using var copy = await PageCopy.OpenAsync<PanelOverlapStepper>(
            _ => new Dictionary<string, object?>
            {
                [nameof(PanelOverlapStepper.WallId)] = EditorWall.WallId,
                [nameof(PanelOverlapStepper.PanelId)] = EditorWall.Panel,
                [nameof(PanelOverlapStepper.NeighbourStaged)] = true,
                [nameof(PanelOverlapStepper.Proposals)] =
                    new List<OverlapProposalDto> { new(EditorWall.NextPanel, EditorWall.Circle, FirstNew, 0.95, false, 2) },
            },
            WithPanels);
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

    private static Func<(double X, double Y, double Radius), Task<Guid?>> Add(PageCopy copy) => at =>
    {
        copy.HandOver("AddStagedHold", FormattableString.Invariant($"{at.X},{at.Y},{at.Radius}"));
        return Task.FromResult<Guid?>(FirstNew);
    };

    private static BigUpdateSession Session() => new(
        EditorWall.WallId,
        EditorWall.Panel,
        [new CarryoverProposal(EditorWall.Circle, FirstNew, 0.95, 2)],
        [],
        [.. EditorWall.PanelHolds(NewHolds).Select(h => h.Id)],
        [new NeighbourOverlap(EditorWall.NextPanel, 1, 0, [])],
        CarriedPanels: [new CarriedPanelOldHolds(0, 0, EditorWall.Id(0xC5), EditorWall.Panel, EditorWall.PanelHolds())],
        CarriedOldHoldIds: [.. EditorWall.PanelHolds().Select(h => h.Id)]);

    private static void WithPanels(IServiceCollection services)
    {
        var panels = Substitute.For<IWallPanelService>();
        panels.GetPanelHoldsAsync(default, default, default).ReturnsForAnyArgs(call =>
            call.ArgAt<Guid>(1) == EditorWall.Panel ? EditorWall.PanelHolds(NewHolds) : EditorWall.PanelHolds());
        panels.GetPanelsAsync(default).ReturnsForAnyArgs(
            [new WallPanelInfo(EditorWall.Panel, 0, 0, false, true, 2, false), new WallPanelInfo(EditorWall.NextPanel, 1, 0, true, false, 2, false)]);
        services.AddSingleton(panels);
        var boulders = Substitute.For<IBoulderService>();
        boulders.GetHoldUsageAsync(default).ReturnsForAnyArgs(_ => EditorWall.UsageAsync());
        services.AddSingleton(boulders);
    }
}
