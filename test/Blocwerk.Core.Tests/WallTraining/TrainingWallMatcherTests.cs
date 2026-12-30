// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Which wall hold is which detected one.</summary>
public sealed class TrainingWallMatcherTests
{
    [Fact]
    public void EachProposalBelongsToOneHold_TheBetterOverlapWins()
    {
        var near = At(0.31, 0.3);
        var exact = At(0.3, 0.3);
        var far = At(0.7, 0.7);

        var linked = TrainingWallMatcher.Link(Labels(near, exact, far), Labels(At(0.3, 0.3)));

        Assert.Equal([exact.Id], linked.Holds.Where(h => h.Origins is not null).Select(h => h.Id));
        Assert.Empty(linked.NotJudged!);
    }

    [Fact]
    public void AProposalNobodyWasAskedAbout_IsNotJudged_AndAnAnsweredOneIs()
    {
        var unknown = At(0.6, 0.6);

        var linked = TrainingWallMatcher.Link(new TrainingLabels { NotHolds = [At(0.21, 0.2)] }, Labels(At(0.2, 0.2), unknown));

        Assert.Equal([unknown.Id], linked.NotJudged!);
        Assert.Null(linked.NotHolds);
    }

    [Fact]
    public void WhatTheDetectorCallsAVolume_BecomesAnArea_AndHoldsNoLongerStandOnIt()
    {
        var volume = At(0.5, 0.5, 0.2);
        var onIt = At(0.5, 0.5) with { StackedOnId = volume.Id };
        var proposed = At(0.5, 0.5, 0.2) with { VolumeHint = true };

        var linked = TrainingWallMatcher.Link(Labels(volume, onIt), Labels(proposed));

        var area = Assert.Single(linked.Areas);
        Assert.Equal((proposed.Id, TrainingAreaKind.Volume), (area.Id, area.Kind));
        var hold = Assert.Single(linked.Holds);
        Assert.Equal((onIt.Id, null), (hold.Id, hold.StackedOnId));
    }

    private static TrainingLabels Labels(params TrainingHold[] holds) => new() { Holds = [.. holds] };

    private static TrainingHold At(double x, double y, double radius = 0.04) => new() { Id = Guid.NewGuid(), X = x, Y = y, Radius = radius };
}
