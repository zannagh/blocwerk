// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// A recognition job a runner held goes straight back to the queue, without using an attempt, when the runner is revoked
/// or its owner is suspended (as the 3D jobs do), instead of waiting out its lease.
/// </summary>
public sealed class RecognitionReleaseTests
{
    [Fact]
    public async Task Revoking_RequeuesTheRecognitionJobItHeld_AtNoCost()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = await f.RunnerAsync("pod");
        var job = await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.Queue.TryClaimAsync(pod, CancellationToken.None);
        Assert.Equal(1, (await f.RowAsync(job.Id)).Attempts);

        var service = new GpuRunnerService(
            h.DbContextFactory, h.CurrentUser, f.Runners.Queue, NullLogger<GpuRunnerService>.Instance, recognition: f.Queue);
        await service.RevokeAsync(pod.Id);

        var row = await f.RowAsync(job.Id);
        Assert.Equal((GpuJobStatus.Queued, (Guid?)null, 0), (row.Status, row.ClaimedByRunnerId, row.Attempts));
    }

    [Fact]
    public async Task Suspending_RequeuesTheRecognitionJobTheirRunnerHeld_AtNoCost()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = await f.RunnerAsync("pod");
        var job = await f.EnqueueAsync(RecognitionLane.Background);
        await f.Queue.TryClaimAsync(pod, CancellationToken.None);
        var appAdmin = new User { Identifier = "app-admin@test", DisplayName = "App Admin", Role = Enums.IdentityRole.Admin };
        await using (var seed = h.CreateContext())
        {
            seed.Users.Add(appAdmin);
            await seed.SaveChangesAsync();
        }

        h.ActingUser = appAdmin;
        await new UserSuspensionService(
            h.DbContextFactory, h.CurrentUser, NullLogger<UserSuspensionService>.Instance, f.Runners.Queue, f.Queue)
            .SuspendAsync(h.Owner.Id);

        var row = await f.RowAsync(job.Id);
        Assert.Equal((GpuJobStatus.Queued, (Guid?)null, 0), (row.Status, row.ClaimedByRunnerId, row.Attempts));
    }
}
