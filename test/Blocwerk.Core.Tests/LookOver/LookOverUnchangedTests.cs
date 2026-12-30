// <copyright file="LookOverUnchangedTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.LookOver.LookOverFixture;

namespace Blocwerk.Core.Tests.LookOver;

/// <summary>
/// "Keep all" for the holds that look unchanged: worked out once, only for holds no boulder uses, and never while the
/// list waits (a list that finds some not worked out yet says so and has them worked out in the background); the one
/// answer keeps exactly the holds that still qualify, a boulder's hold never, nor one that does not look unchanged.
/// </summary>
public class LookOverUnchangedTests
{
    [Fact]
    public async Task ReadingTheList_DoesNotWaitForTheLook_ButHasItWorkedOut_OnlyForHoldsNoBoulderUses()
    {
        using var h = new WallTestHarness();
        var k = await KeptHoldFixture.ApplyAsync(h);

        var views = await Service(h).ListAsync(k.Wall.WallId);

        Assert.True(views.Single(v => v.HoldId == k.UnusedId).LookPending);
        Assert.False(views.Single(v => v.HoldId == k.UsedId).LookPending);
        await LookWorkedOutAsync(h, k.Wall.WallId);
        var findings = await FindingsAsync(h, k.Wall.WallId);
        Assert.NotNull(findings.Single(f => f.HoldId == k.UnusedId).LooksUnchanged);
        Assert.Null(findings.Single(f => f.HoldId == k.UsedId).LooksUnchanged);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task KeepAll_KeepsTheUnchangedHoldsNoBoulderUses_AndNothingElse(bool looksUnchanged, int kept)
    {
        using var h = new WallTestHarness();
        var k = await KeptHoldFixture.ApplyAsync(h);
        var service = Service(h);
        var ids = (await service.ListAsync(k.Wall.WallId)).Select(v => v.Id).ToList();
        await LookWorkedOutAsync(h, k.Wall.WallId);
        await using (var db = h.CreateContext())
        {
            await db.WallLookOverFindings.Where(f => f.WallId == k.Wall.WallId)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.LooksUnchanged, looksUnchanged));
        }

        var result = await service.KeepUnchangedAsync(k.Wall.WallId, ids);

        Assert.Equal(new LookOverBulkResult(kept, 2), result);
        var findings = await FindingsAsync(h, k.Wall.WallId);
        var unused = findings.Single(f => f.HoldId == k.UnusedId);
        Assert.Equal(looksUnchanged ? LookOverFindingStatus.Settled : LookOverFindingStatus.Open, unused.Status);
        Assert.Equal(looksUnchanged, (await HoldAsync(h, k.UnusedId))!.KeptUnconfirmedGeneration is null);

        // The boulder's hold is asked about alone, whatever it looks like.
        Assert.Equal(LookOverFindingStatus.Open, findings.Single(f => f.HoldId == k.UsedId).Status);
        Assert.NotNull((await HoldAsync(h, k.UsedId))!.KeptUnconfirmedGeneration);
    }

    [Fact]
    public async Task KeepAll_LeavesAHoldAnsweredBetweenTheLoadAndTheClaim_AsItWasAnswered()
    {
        using var h = new WallTestHarness();
        var k = await KeptHoldFixture.ApplyAsync(h);
        var service = Service(h);
        var ids = (await service.ListAsync(k.Wall.WallId)).Select(v => v.Id).ToList();
        await LookWorkedOutAsync(h, k.Wall.WallId);
        await using (var db = h.CreateContext())
        {
            await db.WallLookOverFindings.Where(f => f.HoldId == k.UnusedId).ExecuteUpdateAsync(s => s.SetProperty(f => f.LooksUnchanged, true));
        }

        // Someone else answers it after the keep has loaded it, before the keep claims it.
        service.BeforeClaim = (db, id) => db.WallLookOverFindings.Where(f => f.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.Status, LookOverFindingStatus.Settled).SetProperty(f => f.Answer, LookOverAnswer.RemoveHold));

        var result = await service.KeepUnchangedAsync(k.Wall.WallId, ids);

        Assert.Equal(new LookOverBulkResult(0, 2), result);
        var finding = (await FindingsAsync(h, k.Wall.WallId)).Single(f => f.HoldId == k.UnusedId);
        Assert.Equal((LookOverFindingStatus.Settled, (LookOverAnswer?)LookOverAnswer.RemoveHold), (finding.Status, finding.Answer));
    }

    /// <summary>Wall Training tells by the shared time that nobody looked at each of them.</summary>
    [Fact]
    public async Task KeepAll_GivesAllItKeepsOneTime()
    {
        using var h = new WallTestHarness();
        var k = await KeptHoldFixture.ApplyAsync(h);
        var service = Service(h);
        var ids = (await service.ListAsync(k.Wall.WallId)).Select(v => v.Id).ToList();
        await LookWorkedOutAsync(h, k.Wall.WallId);
        await using (var db = h.CreateContext())
        {
            await db.BoulderHolds.Where(b => b.HoldId == k.UsedId).ExecuteDeleteAsync();
            await db.WallLookOverFindings.Where(f => f.WallId == k.Wall.WallId).ExecuteUpdateAsync(s => s.SetProperty(f => f.LooksUnchanged, true));
        }

        var result = await service.KeepUnchangedAsync(k.Wall.WallId, ids);

        Assert.Equal(new LookOverBulkResult(2, 2), result);
        Assert.NotNull(Assert.Single((await FindingsAsync(h, k.Wall.WallId)).Select(f => f.AnsweredAt).Distinct()));
    }

    [Fact]
    public async Task KeepAll_IsNotTakenTwice()
    {
        using var h = new WallTestHarness();
        var k = await KeptHoldFixture.ApplyAsync(h);
        var service = Service(h);
        var ids = (await service.ListAsync(k.Wall.WallId)).Select(v => v.Id).ToList();
        await LookWorkedOutAsync(h, k.Wall.WallId);
        await using (var db = h.CreateContext())
        {
            await db.WallLookOverFindings.Where(f => f.HoldId == k.UnusedId).ExecuteUpdateAsync(s => s.SetProperty(f => f.LooksUnchanged, true));
        }

        await service.KeepUnchangedAsync(k.Wall.WallId, ids);
        var again = await service.KeepUnchangedAsync(k.Wall.WallId, ids);

        Assert.Equal(new LookOverBulkResult(0, 2), again);
    }

    /// <summary>Waits until the background check the list started has marked the hold no boulder uses.</summary>
    private static async Task LookWorkedOutAsync(WallTestHarness h, Guid wallId)
    {
        for (var i = 0; i < 300; i++)
        {
            if ((await FindingsAsync(h, wallId)).All(f => f is not { Kind: LookOverFindingKind.NotFound, HoldKept: true, BouldersAtApply: 0, LooksUnchanged: null }))
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail("The look was not worked out in 30 s.");
    }
}
