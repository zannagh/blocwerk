// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.MarkerPlanning;
using Blocwerk.Core.Refresh;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>A panel update with every list filled and every nullable object set, so that each nested type is checked.</summary>
internal static class RefreshAnswerSeed
{
    public static WallRefreshView View(Guid wallId, Guid refreshId) => new(
        refreshId,
        wallId,
        WallRefreshStatus.ReadyToApply,
        [Photo()],
        [new RefreshVideo("stored.mov", "walk.mov", 10)],
        [new PanelPick(0, 0, Guid.NewGuid(), PanelPickConfidence.Medium, [new PanelPhotoCandidate(Guid.NewGuid(), 0.9, 0.8, 0.7)], Guid.NewGuid())],
        [new RefreshStep("sort", "Sorting", RefreshStepState.Done, "done")],
        Summary(),
        Capture(wallId),
        true,
        "The summary was made again.",
        DateTimeOffset.UtcNow,
        Guid.NewGuid(),
        Guid.NewGuid(),
        true,
        true,
        true,
        new RefreshLookOver(DateTimeOffset.UtcNow, 2),
        true,
        new RefreshRevisionPreview("Test Wall", 30, 3),
        true,
        new WallUncheckedModel(30, 1, 2.5, [new ClampedSurface("Roof", 95, 90)], true));

    public static CapturePhotoResult Photo() => new(Guid.NewGuid(), 0, "a.jpg", 4000, 3000, 26, [1], ["blurry"]);

    private static RefreshSummary Summary() => new(
        1,
        1,
        1,
        1,
        1,
        1,
        1,
        1,
        1,
        ["Centre panel"],
        1,
        1,
        Guid.NewGuid(),
        Guid.NewGuid(),
        DateTimeOffset.UtcNow,
        "v1",
        true,
        1,
        1,
        DateTimeOffset.UtcNow,
        [new MovedHoldLine(Guid.NewGuid(), Guid.NewGuid(), "Jug", 60, HoldMoveSource.ThreeD, HoldMoveOutcome.Kept, "moved 6 cm, kept", ["Red one"], 12)],
        1,
        1,
        1,
        [new NotFoundHoldLine(Guid.NewGuid(), "Jug", HoldMoveOutcome.NotFound, "not found again", ["Red one"])],
        new RefreshFullRevision([new RevisionPanelLine("Centre panel", 40)], 40, 30, ["Red one"]),
        1,
        [new BoulderRef(Guid.NewGuid(), "Red one")],
        1,
        [Guid.NewGuid()],
        true);

    private static WallCaptureSummary Capture(Guid wallId) => new(
        Guid.NewGuid(),
        DateTimeOffset.UtcNow,
        WallCaptureStatus.Imported,
        1,
        "Done",
        "error",
        "notes",
        3,
        Guid.NewGuid(),
        DateTimeOffset.UtcNow,
        new MarkerPlacementCheck(4, 3, 3, [new MarkerPlacementFinding(MarkerPlacementIssue.WrongSegment, 1, 0, 1, 2.5, "Wrong surface")]),
        SplatQuality.High,
        "holds placed",
        "view skipped",
        wallId,
        [new WallGeometryModelCheck(WallGeometryModelCheck.KindGravity, WallGeometryModelCheck.Info, "level")],
        "waiting",
        true,
        1,
        true,
        true);
}
