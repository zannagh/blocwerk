// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Export;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Splits by group: similar photos never land in two splits, a split is kept, test wins a join.</summary>
public sealed class TrainingSplitPlannerTests
{
    [Fact]
    public void SimilarPhotos_ShareOneSplit_AlsoMirrored()
    {
        var a = Photo(0x0F0F_0F0F_0F0F_0F0FL, 0x7070_7070_7070_7070L);
        var close = Photo(0x0F0F_0F0F_0F0F_0F0EL, 1);
        var mirrored = Photo(0x1234, 0x0F0F_0F0F_0F0F_0F0FL);
        var far = Photo(unchecked((long)0xF0F0_F0F0_F0F0_F0F0UL), unchecked((long)0xFFFF_FFFF_0000_0000UL));

        var plan = TrainingSplitPlanner.Plan([a, close, mirrored, far], new Dictionary<Guid, string>());

        Assert.Equal(plan.Groups[a.ProjectId], plan.Groups[close.ProjectId]);
        Assert.Equal(plan.Groups[a.ProjectId], plan.Groups[mirrored.ProjectId]);
        Assert.NotEqual(plan.Groups[a.ProjectId], plan.Groups[far.ProjectId]);
        Assert.Single(new[] { a, close, mirrored }.Select(p => plan.Splits[p.ProjectId]).Distinct());
    }

    [Fact]
    public void AStoredSplit_IsKept_AndWhenGroupsJoinTestWins()
    {
        var a = Photo(0x00FF, 9);
        var b = Photo(0x00FE, 9);

        var kept = TrainingSplitPlanner.Plan([a], new Dictionary<Guid, string> { [a.ProjectId] = TrainingSplitPlanner.Val });
        Assert.Equal(TrainingSplitPlanner.Val, kept.Splits[a.ProjectId]);

        var joined = TrainingSplitPlanner.Plan(
            [a, b], new Dictionary<Guid, string> { [a.ProjectId] = TrainingSplitPlanner.Train, [b.ProjectId] = TrainingSplitPlanner.Test });
        Assert.Equal(TrainingSplitPlanner.Test, joined.Splits[a.ProjectId]);
        Assert.Equal(TrainingSplitPlanner.Test, joined.Splits[b.ProjectId]);
        Assert.Single(joined.MergedGroups);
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
