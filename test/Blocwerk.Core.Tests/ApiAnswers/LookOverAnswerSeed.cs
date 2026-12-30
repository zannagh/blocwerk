// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>Look-over answers with every list filled and every nullable object set, so that each nested type is checked.</summary>
internal static class LookOverAnswerSeed
{
    public static WallLookOverState State() => new(
        true,
        DateTimeOffset.UtcNow,
        2,
        1,
        2,
        DateTimeOffset.UtcNow,
        "Owner",
        true,
        1,
        1,
        1,
        1,
        3,
        new WallUncheckedModel(30, 1, 2.5, [new ClampedSurface("Roof", 95, 90)], true));

    public static LookOverFindingView Finding() => new(
        Guid.NewGuid(),
        LookOverFindingKind.UnsureMatch,
        LookOverFindingStatus.Settled,
        LookOverAnswer.Settle,
        2,
        Guid.NewGuid(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        "Jug",
        true,
        true,
        0.5,
        0.7,
        true,
        [new LookOverBoulder(Guid.NewGuid(), "Red one", true)],
        [LookOverAnswer.Settle],
        true,
        "Owner",
        1,
        1,
        true,
        true,
        true,
        true,
        true,
        LookOverCloseReason.RemovedInEditor,
        [new LookOverPicture(CheckCropView.Old, [Outline()])],
        Guid.NewGuid(),
        0.5,
        0.5,
        "OnMarker",
        0.2,
        1,
        true,
        true);

    public static PanelHold Hold() => new(
        Guid.NewGuid(), 0.5, 0.5, 0.03, "red", HoldCategory.Hand, Ring(), true, [Ring()], true, Guid.NewGuid(), 0.1, 0.2, 0.3, 0.4);

    private static LookOverOutline Outline() => new(0.5, 0.5, 0.1, Ring(), [Ring()], "red", true, true);

    private static List<ShapePoint> Ring() => [new() { Dx = 0.1, Dy = 0.1 }];
}
