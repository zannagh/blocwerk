// <copyright file="LookOverUnchangedTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.LookOver.LookOverFixture;

namespace Blocwerk.Core.Tests.LookOver;

/// <summary>
/// "Keep all" for the holds that look unchanged: worked out once when the list is read, and only for holds no boulder
/// uses; the one answer keeps exactly the holds that still qualify, a boulder's hold never, nor one that does not look
/// unchanged.
/// </summary>
public class LookOverUnchangedTests
{
    [Fact]
    public async Task ReadingTheList_WorksOutTheLook_OnlyForHoldsNoBoulderUses()
    {
        using var h = new WallTestHarness();
        var k = await KeptHoldFixture.ApplyAsync(h);

        await Service(h).ListAsync(k.Wall.WallId);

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
    public async Task KeepAll_IsNotTakenTwice()
    {
        using var h = new WallTestHarness();
        var k = await KeptHoldFixture.ApplyAsync(h);
        var service = Service(h);
        var ids = (await service.ListAsync(k.Wall.WallId)).Select(v => v.Id).ToList();
        await using (var db = h.CreateContext())
        {
            await db.WallLookOverFindings.Where(f => f.HoldId == k.UnusedId).ExecuteUpdateAsync(s => s.SetProperty(f => f.LooksUnchanged, true));
        }

        await service.KeepUnchangedAsync(k.Wall.WallId, ids);
        var again = await service.KeepUnchangedAsync(k.Wall.WallId, ids);

        Assert.Equal(new LookOverBulkResult(0, 2), again);
    }
}
