// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>The failed jobs of a person's runners go with the account (the database deletes them with the runner); those of other runners stay.</summary>
public class ErasedRunnerFailureTests
{
    [Fact]
    public async Task DeletingAnAccount_DeletesTheFailuresOfItsRunners()
    {
        using var harness = new WallTestHarness();
        var fixture = await DeletionFixture.CreateAsync(harness);
        var (own, other) = (Runner("own", fixture.LeaverId), Runner("other", harness.Owner.Id));
        await using (var db = harness.CreateContext())
        {
            db.GpuRunners.AddRange(own, other);
            var capture = new WallCapture { WallId = harness.WallId, CreatedByUserId = harness.Owner.Id };
            db.WallCaptures.Add(capture);
            var job = new GpuJob { WallId = harness.WallId, CaptureId = capture.Id, BundlePath = "b", BundleSha256 = "s", PreparedPath = "p" };
            db.GpuJobs.Add(job);
            db.GpuRunnerFailures.AddRange(Failure(own, job), Failure(other, job));
            await db.SaveChangesAsync();
        }

        Assert.True(await fixture.Service.DeleteAsync(fixture.LeaverId));

        await using var after = harness.CreateContext();
        Assert.Equal(other.Id, Assert.Single(await after.GpuRunnerFailures.ToListAsync()).RunnerId);
    }

    private static GpuRunner Runner(string name, Guid owner) => new() { Name = name, KeyHash = name, KeyPrefix = "bwr_x", OwnerUserId = owner };

    private static GpuRunnerFailure Failure(GpuRunner runner, GpuJob job) =>
        new() { RunnerId = runner.Id, JobId = job.Id, WallId = job.WallId, At = DateTimeOffset.UtcNow, Reason = "out of memory" };
}
