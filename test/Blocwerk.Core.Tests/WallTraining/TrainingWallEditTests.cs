// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A hold from the wall that somebody changes here: the bundle says what was done to it, like for any other.</summary>
public sealed class TrainingWallEditTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task Relabelling_IsRelabelled()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await MadeAsync(s);

        await EditAsync(s, made, 0.8, hold => hold.Color = "red");

        await AssertDoneAsync(s, made, BundleOrigins.Relabelled, 1);
    }

    [Fact]
    public async Task Moving_IsMoved()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await MadeAsync(s);

        await EditAsync(s, made, 0.8, hold => hold.Y += 0.1);

        await AssertDoneAsync(s, made, BundleOrigins.Moved, 1);
    }

    [Fact]
    public async Task Merging_IsMerged()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await MadeAsync(s);
        var holds = await LabelsAsync(made);

        await Tools(s).MergeAsync(made, holds.Single(x => x.X == 0.3).Id, holds.Single(x => x.X == 0.34).Id);

        await AssertDoneAsync(s, made, BundleOrigins.Merged, 1);
    }

    [Fact]
    public async Task Splitting_IsSplit_OnBothParts()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await MadeAsync(s);
        var hold = (await LabelsAsync(made)).Single(x => x.X == 0.8);

        await Tools(s).SplitAsync(made, hold.Id, [new NormalizedPoint(0.8, 0.3), new NormalizedPoint(0.8, 0.7)], []);

        await AssertDoneAsync(s, made, BundleOrigins.Split, 2);
    }

    /// <summary>The app sends every hold with each save, and a name is no label: neither says anything about a hold.</summary>
    [Fact]
    public async Task ARenameAndASaveOfAllHolds_LeaveThemFromTheWall_AndNotChecked()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await MadeAsync(s);

        await EditAsync(s, made, 0.8, hold => hold.Name = "Crimp");
        var all = (await LabelsAsync(made)).Select(l => TrainingHoldMapper.ToHold(l, made)).ToList();
        await s.Drafts().SaveAsync(made, await s.StampAsync(made), new TrainingDraftChanges([], all, []));

        Assert.Equal("Crimp", (await LabelsAsync(made)).Single(l => l.X == 0.8).Name);
        var holds = (await s.DocumentAsync(made)).Holds;
        Assert.Equal(3, holds.Count);
        Assert.All(holds, x => Assert.Equal((BundleOrigins.FromWall, false), (Assert.Single(x.Actions), x.Checked)));

        // A real change of the renamed one still counts.
        await EditAsync(s, made, 0.8, hold => hold.Color = "red");
        await AssertDoneAsync(s, made, BundleOrigins.Relabelled, 1);
    }

    [Fact]
    public async Task Right_ChecksTheHold_WithoutMakingItLookEdited()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await MadeAsync(s);
        var hold = (await LabelsAsync(made)).Single(l => l.X == 0.8);

        await s.Drafts().SayRightAsync(made, await s.StampAsync(made), hold.Id, right: true);
        await EditAsync(s, made, 0.8, x => x.Name = "Crimp");

        var said = (await s.DocumentAsync(made)).Holds.Single(x => x.Checked);
        Assert.Equal((hold.Id, BundleOrigins.FromWall), (said.Id, Assert.Single(said.Actions)));

        // Changed after all: the change is what the bundle says, and it stays checked.
        await EditAsync(s, made, 0.8, x => x.Y += 0.1);
        await AssertDoneAsync(s, made, BundleOrigins.Moved, 1);
    }

    /// <summary>Of three holds, one taken back and two untouched; then one that was moved first, then taken back.</summary>
    [Fact]
    public async Task TheConfirmWarning_CountsUntouchedAndTakenBackHolds_EachOnce()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await MadeAsync(s);
        var hold = (await LabelsAsync(made)).Single(l => l.X == 0.8).Id;
        await s.Drafts().SayRightAsync(made, await s.StampAsync(made), hold, right: true);
        Assert.Contains("2 detected hold(s) were not checked", await WarningAsync(s, made), StringComparison.Ordinal);

        await s.Drafts().SayRightAsync(made, await s.StampAsync(made), hold, right: false);
        Assert.Contains("3 detected hold(s) were not checked", await WarningAsync(s, made), StringComparison.Ordinal);

        await EditAsync(s, made, 0.8, x => x.Y += 0.1);
        Assert.Contains("2 detected hold(s) were not checked", await WarningAsync(s, made), StringComparison.Ordinal);
        await s.Drafts().SayRightAsync(made, await s.StampAsync(made), hold, right: false);
        Assert.Contains("3 detected hold(s) were not checked", await WarningAsync(s, made), StringComparison.Ordinal);
    }

    /// <summary>Two overlapping round holds and a third far away, all as the detector finds them.</summary>
    private static async Task<Guid> MadeAsync(TrainingScenario s)
    {
        var made = await s.MadeAsync(Auto(0.3, 0.4, 0.04), Auto(0.34, 0.4, 0.04), Auto(0.8, 0.5, 0.06));
        await s.DetectAsync(
            made, new DetectedHold(0.3, 0.4, 0.04, null, 0.9), new DetectedHold(0.34, 0.4, 0.04, null, 0.9), new DetectedHold(0.8, 0.5, 0.06, null, 0.9));
        Assert.All((await s.DocumentAsync(made)).Holds, x => Assert.Equal([BundleOrigins.FromWall], x.Actions));
        return made;
    }

    /// <summary>So many holds carry the action, are checked and no longer from the wall; all the others still are.</summary>
    private static async Task AssertDoneAsync(TrainingScenario s, Guid made, string action, int count)
    {
        var changed = (await s.DocumentAsync(made)).Holds.Where(x => !x.Actions.SequenceEqual([BundleOrigins.FromWall])).ToList();
        Assert.Equal(count, changed.Count);
        Assert.All(changed, x =>
        {
            Assert.Contains(action, x.Actions);
            Assert.DoesNotContain(BundleOrigins.FromWall, x.Actions);
            Assert.DoesNotContain(BundleOrigins.Added, x.Actions);
            Assert.True(x.Checked);
        });
    }

    private static async Task<string> WarningAsync(TrainingScenario s, Guid made) =>
        Assert.Single((await s.Bundles().CheckAsync(made))!.Warnings, w => w.Contains("not checked", StringComparison.Ordinal));

    private static Hold Auto(double x, double y, double radius) => new() { X = x, Y = y, Radius = radius, IsAutoDetected = true, Confidence = 0.9 };

    private static TrainingMergeSplitService Tools(TrainingScenario s) => new(new TrainingDraftWriter(s.Harness.DbContextFactory, s.Gate()));

    private async Task EditAsync(TrainingScenario s, Guid made, double x, Action<Hold> edit)
    {
        var hold = TrainingHoldMapper.ToHold((await LabelsAsync(made)).Single(l => l.X == x), made);
        edit(hold);
        await s.Drafts().SaveAsync(made, await s.StampAsync(made), new TrainingDraftChanges([], [hold], []));
    }

    private async Task<IReadOnlyList<TrainingHold>> LabelsAsync(Guid made)
    {
        await using var db = h.CreateContext();
        return TrainingLabels.Parse((await db.TrainingProjects.SingleAsync(p => p.Id == made)).DraftJson).Holds;
    }
}
