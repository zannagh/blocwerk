// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition;

namespace Blocwerk.Core.Tests;

/// <summary>Two runners asking at the same moment on Postgres: each gets one job, in queue order, none twice.</summary>
public class JobPriorityClaimRaceTests
{
    [PostgresFact]
    public async Task TwoClaimsAtOnce_TakeTheTwoFirstJobsOfTheQueue()
    {
        using var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        using var f = await RecognitionFixture.CreateAsync(h);
        var first = await f.RunnerAsync("one");
        var second = await f.RunnerAsync("two");
        var admin = await JobPriorityOrderTests.AddUserAsync(h, IdentityRole.Admin, null);
        var low = await f.EnqueueAsync(RecognitionLane.Background);
        var high = await f.EnqueueAsync(RecognitionLane.Background, requestedBy: admin);
        var later = await f.EnqueueAsync(RecognitionLane.Background);

        var claimed = await Task.WhenAll(
            f.Queue.TryClaimAsync(first, CancellationToken.None),
            f.Queue.TryClaimAsync(second, CancellationToken.None));

        Assert.Equal(new[] { low.Id, high.Id }.Order(), claimed.Select(j => j!.Id).Order());
        Assert.DoesNotContain(later.Id, claimed.Select(j => j!.Id));
    }

    [Fact]
    public async Task ARunnerTakesItsOwnWallsFirst_WhateverThePriorities()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var shared = await f.RunnerAsync("own", walls: [h.WallId]);
        var other = await f.Runners.AddWallAsync("other", foreign: true);
        await using (var db = h.CreateContext())
        {
            (await db.GpuRunners.FindAsync(shared.Id))!.SharedWithOtherWalls = true;
            await db.SaveChangesAsync();
        }

        var approver = await f.Runners.OwnerOfAsync(other);
        await f.Runners.ApproveAsync(other, shared, approver);
        var admin = await JobPriorityOrderTests.AddUserAsync(h, IdentityRole.Admin, null);
        await f.EnqueueAsync(RecognitionLane.Interactive, wallId: other, requestedBy: admin);
        var own = await f.EnqueueAsync(RecognitionLane.Background);

        Assert.Equal(own.Id, (await f.Queue.TryClaimAsync(shared, CancellationToken.None))?.Id);
    }
}
