// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Pages.WallTraining;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// Opens the editor as each of its five places does: a wall's panel, a wall with one photo, the wall's border in the settings,
/// one outline of an update, and training labels. The first three are written in <c>WallDetail</c>, which is too much page to
/// render here: their parameters are repeated, and <see cref="EditorPlaceParametersTests"/> compares them with that page.
/// </summary>
internal static class EditorPlaces
{
    /// <summary>The editor of one panel of a big wall.</summary>
    public static Task<PageCopy> PanelAsync(Action<IServiceCollection>? more = null) =>
        PageCopy.OpenAsync<WallPhotoEditor>(copy => Panel(copy, EditorWall.Panel, EditorWall.Holds()), WithMergeSplit + more);

    /// <summary>What the page gives the editor of the panel <paramref name="panel"/>.</summary>
    public static Dictionary<string, object?> Panel(PageCopy copy, Guid panel, List<Hold> holds) =>
        new Dictionary<string, object?>
        {
            [nameof(WallPhotoEditor.WallId)] = EditorWall.WallId,
            [nameof(WallPhotoEditor.ResetToken)] = panel,
            [nameof(WallPhotoEditor.PhotoUrlOverride)] = "/photo-of-the-panel",
            [nameof(WallPhotoEditor.ScanPanelId)] = panel,
            [nameof(WallPhotoEditor.ScanPhotoSha)] = EditorScans.Shown,
            [nameof(WallPhotoEditor.Holds)] = holds,
            [nameof(WallPhotoEditor.ShowKeptHolds)] = true,
            [nameof(WallPhotoEditor.BorderPoints)] = new List<ShapePoint>(),
            [nameof(WallPhotoEditor.CanEdit)] = true,
            [nameof(WallPhotoEditor.BottomToolbar)] = true,
            [nameof(WallPhotoEditor.ChangeReview)] = true,
            [nameof(WallPhotoEditor.CarriedHoldIds)] = EditorWall.Carried(),
            [nameof(WallPhotoEditor.OnRedetectRequested)] = copy.Host(nameof(WallPhotoEditor.OnRedetectRequested)),
            [nameof(WallPhotoEditor.HasMultiplePanels)] = true,
            [nameof(WallPhotoEditor.OnLinkPanels)] = copy.Host(nameof(WallPhotoEditor.OnLinkPanels)),
        }.With(WallCallbacks(copy));

    /// <summary>The wall with one photo: edited by who may, looked at by everybody. An admin may change the border, also while only looking.</summary>
    public static Task<PageCopy> SinglePhotoAsync(bool editing, bool admin, string? shareToken = null, Action<IServiceCollection>? more = null) => PageCopy.OpenAsync<WallPhotoEditor>(
        copy => new Dictionary<string, object?>
        {
            [nameof(WallPhotoEditor.WallId)] = EditorWall.WallId,
            [nameof(WallPhotoEditor.Holds)] = EditorWall.Holds(),
            [nameof(WallPhotoEditor.ShowKeptHolds)] = editing,
            [nameof(WallPhotoEditor.BorderPoints)] = EditorWall.Border(),
            [nameof(WallPhotoEditor.CanEdit)] = editing,
            [nameof(WallPhotoEditor.CanEditShape)] = admin,
            [nameof(WallPhotoEditor.ShareToken)] = shareToken,
            [nameof(WallPhotoEditor.BottomToolbar)] = editing,
            [nameof(WallPhotoEditor.OnBorderChanged)] = Border(copy),
        }.With(WallCallbacks(copy, usage: shareToken is null)),
        WithMergeSplit + more);

    /// <summary>The border of the wall, in the wall's settings.</summary>
    public static Task<PageCopy> BorderOnlyAsync(Action<IServiceCollection>? more = null) => PageCopy.OpenAsync<WallPhotoEditor>(copy => new Dictionary<string, object?>
    {
        [nameof(WallPhotoEditor.WallId)] = EditorWall.WallId,
        [nameof(WallPhotoEditor.Holds)] = EditorWall.Holds(),
        [nameof(WallPhotoEditor.BorderPoints)] = EditorWall.Border(),
        [nameof(WallPhotoEditor.CanEdit)] = false,
        [nameof(WallPhotoEditor.CanEditShape)] = true,
        [nameof(WallPhotoEditor.BorderOnly)] = true,
        [nameof(WallPhotoEditor.OnBorderChanged)] = Border(copy),
    },
    more);

    /// <summary>One outline of an update, in the shape review.</summary>
    public static Task<PageCopy> AdjustShapeAsync(Action<IServiceCollection>? more = null) => PageCopy.OpenAsync<ShapeAdjustOverlay>(copy => new Dictionary<string, object?>
    {
        [nameof(ShapeAdjustOverlay.WallId)] = EditorWall.WallId,
        [nameof(ShapeAdjustOverlay.PhotoUrl)] = "/staged-photo",
        [nameof(ShapeAdjustOverlay.Proposal)] = new ShapeProposalInfo(
            EditorWall.Outline, EditorWall.Panel, 0, 0, 0.45, 0.35, 0.021, default, default, 0.8, 1000, 1000, EditorWall.Octagon(0.03), null, null, default, null),
        [nameof(ShapeAdjustOverlay.OnSave)] = copy.Host<List<ShapePoint>>(
            nameof(ShapeAdjustOverlay.OnSave), points => BatchText.Of(new Hold { Id = EditorWall.Outline, ShapePoints = points })),
        [nameof(ShapeAdjustOverlay.OnCancel)] = copy.Host(nameof(ShapeAdjustOverlay.OnCancel)),
    },
    more);

    /// <summary>The labels of a training photo.</summary>
    public static Task<PageCopy> TrainingAsync(Action<IServiceCollection>? more = null)
    {
        var labels = new TrainingLabels
        {
            Holds = [.. EditorWall.Holds().Where(h => !h.IsVirtual).Take(4).Select(h => TrainingHoldMapper.ToLabel(h, null))],
        };
        var drafts = Substitute.For<ITrainingDraftService>();
        drafts.GetAsync(default).ReturnsForAnyArgs(new TrainingDraft(labels, 3, TrainingDetectionState.Done, null, Editable: true, Unchecked: [EditorWall.Outline]));
        drafts.SaveAsync(default, default, null!).ReturnsForAnyArgs(new TrainingSaveResult(TrainingSaveOutcome.Saved, 4));
        return PageCopy.OpenAsync<TrainingLabelEditor>(
            _ => new Dictionary<string, object?> { [nameof(TrainingLabelEditor.ProjectId)] = EditorWall.WallId },
            services =>
            {
                services.AddSingleton(drafts)
                    .AddSingleton(new TrainingMergeSplitService(null!))
                    .AddSingleton(new CircuitEditFlush(new EditFlushHub(NullLogger<EditFlushHub>.Instance)));
                more?.Invoke(services);
            });
    }

    private static Dictionary<string, object?> WallCallbacks(PageCopy copy, bool usage = true) => new()
    {
        [nameof(WallPhotoEditor.OnBatchSave)] = copy.Host<WallPhotoEditor.BatchChanges>(nameof(WallPhotoEditor.OnBatchSave), BatchText.Of),
        [nameof(WallPhotoEditor.OnMarkHoldModified)] = copy.Host<Guid>(nameof(WallPhotoEditor.OnMarkHoldModified)),
        [nameof(WallPhotoEditor.OnMakeHoldActual)] = copy.Host<Guid>(nameof(WallPhotoEditor.OnMakeHoldActual)),
        [nameof(WallPhotoEditor.OnMergeVirtualHold)] = copy.Host<(Guid, Guid)>(nameof(WallPhotoEditor.OnMergeVirtualHold)),
        [nameof(WallPhotoEditor.OnJoinVirtualHolds)] = copy.Host<(Guid, Guid)>(nameof(WallPhotoEditor.OnJoinVirtualHolds)),
        [nameof(WallPhotoEditor.OnHoldsRestructured)] = copy.Host(nameof(WallPhotoEditor.OnHoldsRestructured)),
        [nameof(WallPhotoEditor.OnRestoreUnchangedHold)] = copy.Host<Guid>(nameof(WallPhotoEditor.OnRestoreUnchangedHold)),
        [nameof(WallPhotoEditor.OnRequestHoldUsage)] = usage ? (Func<Task<Dictionary<Guid, List<HoldUsageRef>>>>)EditorWall.UsageAsync : null,
    };

    private static object Border(PageCopy copy) => copy.Host<List<ShapePoint>>(
        nameof(WallPhotoEditor.OnBorderChanged), points => string.Join(' ', points.Select(p => FormattableString.Invariant($"{p.Dx},{p.Dy}"))));

    // A wall whose merges and splits always work.
    private static void WithMergeSplit(IServiceCollection services)
    {
        List<NormalizedPoint> Box(double x) => [new(x, 0.3), new(x + 0.1, 0.3), new(x + 0.1, 0.4), new(x, 0.4)];
        var tool = Substitute.For<IHoldMergeSplitService>();
        tool.PreviewMergeAsync(default, default, default).ReturnsForAnyArgs(new HoldMergePreview(
            EditorWall.Outline, new HoldToolOutline(Box(0.1), []), Bridged: true, new Dictionary<Guid, int> { [EditorWall.Circle] = 2 }, 1));
        tool.PreviewSplitAsync(default, default, null!).ReturnsForAnyArgs(new HoldSplitPreview(
            null, new HoldToolOutline(Box(0.4), []), new HoldToolOutline(Box(0.5), []), [new HoldSplitBoulder(EditorWall.Id(0xB1), "Morning Light", false)], 1));
        var done = new HoldToolResult(EditorWall.Id(0xD1), EditorWall.Outline, EditorWall.Circle, 1, 1);
        tool.MergeAsync(default, default, default).ReturnsForAnyArgs(done);
        tool.SplitAsync(default, default, null!, null!).ReturnsForAnyArgs(done);
        tool.UndoAsync(default, default).ReturnsForAnyArgs(new ChangeJournalRevertResult(true, EditorWall.Id(0xD1), EditorWall.Id(0xD2), [], null));
        services.AddSingleton(tool);
    }

    private static Dictionary<string, object?> With(this Dictionary<string, object?> parameters, Dictionary<string, object?> more)
    {
        foreach (var (name, value) in more)
        {
            parameters[name] = value;
        }

        return parameters;
    }
}
