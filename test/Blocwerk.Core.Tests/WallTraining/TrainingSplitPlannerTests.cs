// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Export;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Splits by group; a photo's split never changes; new photos are compared with every stored split.</summary>
public sealed class TrainingSplitPlannerTests
{
    private const long Base = 0x0F0F_0F0F_0F0F_0F0FL;
    private const long Close = 0x0F0F_0F0F_0F0F_0F0EL;
    private const long Far = unchecked((long)0xF0F0_F0F0_F0F0_F0F0UL);
    private const long Other = unchecked((long)0xFFFF_FFFF_0000_0000UL);

    [Fact]
    public void SimilarNewPhotos_ShareOneSplit_AlsoMirrored()
    {
        var a = Photo(Base, Other);
        var close = Photo(Close, Other);
        var mirrored = Photo(0x00FF_00FF_0000_0000L, Base);
        var far = Photo(Far, unchecked((long)0xFFFF_0000_FFFF_0000UL));

        var plan = TrainingSplitPlanner.Plan([a, close, mirrored, far], []);

        Assert.Equal(plan.Groups[a.ProjectId], plan.Groups[close.ProjectId]);
        Assert.Equal(plan.Groups[a.ProjectId], plan.Groups[mirrored.ProjectId]);
        Assert.NotEqual(plan.Groups[a.ProjectId], plan.Groups[far.ProjectId]);
        Assert.Single(new[] { a, close, mirrored }.Select(p => plan.Splits[p.ProjectId]).Distinct());
        Assert.Equal(4, plan.New.Count);
    }

    [Fact]
    public void AnExportedPhoto_KeepsItsSplit_AndIsNotNewAgain()
    {
        var a = Photo(Base, Other);

        var plan = TrainingSplitPlanner.Plan([a], [new StoredSplit(a.ProjectId, TrainingSplitPlanner.Test, "its-group", Base, Other)]);

        Assert.Equal(TrainingSplitPlanner.Test, plan.Splits[a.ProjectId]);
        Assert.Equal("its-group", plan.Groups[a.ProjectId]);
        Assert.Empty(plan.New);
    }

    [Fact]
    public void ANewPhotoLikeOneFromAnEarlierDownload_TakesItsSplit_EvenWhenThatOneIsNotInThisDownload()
    {
        var earlier = new StoredSplit(Guid.NewGuid(), TrainingSplitPlanner.Test, "g1", Base, Other);
        var copy = Photo(Close, Far);
        var friendOfCopy = Photo(0x0F0F_0F0F_0F0F_0F0CL, Far);

        var plan = TrainingSplitPlanner.Plan([copy, friendOfCopy], [earlier]);

        Assert.Equal(TrainingSplitPlanner.Test, plan.Splits[copy.ProjectId]);
        Assert.Equal(TrainingSplitPlanner.Test, plan.Splits[friendOfCopy.ProjectId]);
    }

    [Fact]
    public void ANewPhotoLikePhotosInDifferentSplits_IsLeftOut()
    {
        var inTrain = new StoredSplit(Guid.NewGuid(), TrainingSplitPlanner.Train, "g1", Base, Other);
        var inTest = new StoredSplit(Guid.NewGuid(), TrainingSplitPlanner.Test, "g2", 0x0F0F_0F0F_0F0F_0F0CL, Other);
        var between = Photo(Close, Far);

        var plan = TrainingSplitPlanner.Plan([between], [inTrain, inTest]);

        Assert.Equal([between.ProjectId], plan.LeftOut);
        Assert.False(plan.Splits.ContainsKey(between.ProjectId));
        Assert.Empty(plan.New);
    }

    [Fact]
    public void NewGroups_SplitRoughlyEightyTenTen_ByTheirKeyAlone()
    {
        var splits = Enumerable.Range(0, 2000).Select(i => TrainingSplitPlanner.FromKey(i.ToString("x16"))).ToList();

        Assert.Equal(splits, Enumerable.Range(0, 2000).Select(i => TrainingSplitPlanner.FromKey(i.ToString("x16"))));
        Assert.InRange(splits.Count(s => s == TrainingSplitPlanner.Train), 1500, 1700);
        Assert.InRange(splits.Count(s => s == TrainingSplitPlanner.Test), 130, 270);
    }

    private static ExportPhoto Photo(long hash, long mirrored) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 1, "f.zip", "h", hash, mirrored, 100);
}
