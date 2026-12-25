// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The five steps of a wall update that have the small touch-up bar, opened on <see cref="EditorWall"/>.</summary>
internal static class TouchupBarPlaces
{
    private const int NewHolds = 0x20;

    private static readonly Guid FirstNew = EditorWall.PanelHolds(NewHolds)[0].Id;

    /// <summary>Opens the step whose component is called <paramref name="step"/>.</summary>
    public static Task<PageCopy> OpenAsync(string step, Action<IServiceCollection>? more = null) => step switch
    {
        nameof(TouchupStep) => TouchUpAsync(more),
        nameof(CarryoverReview) => CarryoverAsync(more),
        nameof(CarryoverStepper) => CarryoverOneByOneAsync(more),
        nameof(CrossGenLinkTool) => ConfirmTheMatchesAsync(more),
        nameof(PanelOverlapStepper) => OverlapsAsync(more),
        _ => throw new ArgumentOutOfRangeException(nameof(step), step, "No such step."),
    };

    /// <summary>The check of the detected holds.</summary>
    public static Task<PageCopy> TouchUpAsync(Action<IServiceCollection>? more = null) => PageCopy.OpenAsync<TouchupStep>(
        _ => new Dictionary<string, object?> { [nameof(TouchupStep.WallId)] = EditorWall.WallId, [nameof(TouchupStep.Session)] = Session() },
        WithPanelsAnd(more));

    /// <summary>The carryover, both photos side by side.</summary>
    public static Task<PageCopy> CarryoverAsync(Action<IServiceCollection>? more = null) => PageCopy.OpenAsync<CarryoverReview>(
        _ => new Dictionary<string, object?> { [nameof(CarryoverReview.WallId)] = EditorWall.WallId, [nameof(CarryoverReview.Session)] = Session() },
        WithPanelsAnd(more));

    /// <summary>The carryover, one hold at a time.</summary>
    public static Task<PageCopy> CarryoverOneByOneAsync(Action<IServiceCollection>? more = null) => PageCopy.OpenAsync<CarryoverStepper>(
        copy => new Dictionary<string, object?>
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
        },
        more);

    /// <summary>The matches of the old holds with the new ones.</summary>
    public static Task<PageCopy> ConfirmTheMatchesAsync(Action<IServiceCollection>? more = null) => PageCopy.OpenAsync<CrossGenLinkTool>(
        copy => new Dictionary<string, object?>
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
        },
        more);

    /// <summary>The overlaps of a neighbour.</summary>
    public static Task<PageCopy> OverlapsAsync(Action<IServiceCollection>? more = null) => PageCopy.OpenAsync<PanelOverlapStepper>(
        _ => new Dictionary<string, object?>
        {
            [nameof(PanelOverlapStepper.WallId)] = EditorWall.WallId,
            [nameof(PanelOverlapStepper.PanelId)] = EditorWall.Panel,
            [nameof(PanelOverlapStepper.NeighbourStaged)] = true,
            [nameof(PanelOverlapStepper.Proposals)] =
                new List<OverlapProposalDto> { new(EditorWall.NextPanel, EditorWall.Circle, FirstNew, 0.95, false, 2) },
        },
        WithPanelsAnd(more));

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

    private static Action<IServiceCollection> WithPanelsAnd(Action<IServiceCollection>? more) => services =>
    {
        WithPanels(services);
        more?.Invoke(services);
    };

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
