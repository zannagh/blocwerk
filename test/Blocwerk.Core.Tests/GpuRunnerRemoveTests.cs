// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Removing a revoked runner: a site admin only; it leaves the lists, and its row, failures and jobs stay.</summary>
public class GpuRunnerRemoveTests
{
    [Fact]
    public async Task Remove_HidesARevokedRunner_AndKeepsItsRowFailuresAndJobName()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, job) = await SeedRevokedAsync(h, f);
        await GpuRunnerServiceTests.MakeSiteAdminAsync(h, h.Owner);

        await Service(h, f).RemoveAsync(runner.Id);
        DateTimeOffset? first;
        await using (var db = h.CreateContext())
        {
            first = (await db.GpuRunners.SingleAsync()).RemovedAt;
        }

        await Service(h, f).RemoveAsync(runner.Id);

        Assert.Empty(await Service(h, f).ListAllAsync());
        var overview = await Overview(h, f).GetAsync(default);
        Assert.Empty(overview.Runners);
        var removed = Assert.Single(overview.Removed);
        Assert.Equal((runner.Id, "old GPU", 1, "out of memory"), (removed.Id, removed.Name, removed.Failures.Count, removed.Failures.LastReason));
        await using var after = h.CreateContext();
        Assert.NotNull(first);
        Assert.Equal(first, (await after.GpuRunners.SingleAsync()).RemovedAt);
        Assert.Equal(1, await after.GpuRunnerFailures.CountAsync());
        Assert.Equal("old GPU", await after.GpuJobs.Where(j => j.Id == job).Select(j => j.ClaimedByRunner!.Name).SingleAsync());
    }

    [Fact]
    public async Task AnOwnerWhoIsNoSiteAdmin_DoesNotSeeRemovedRunners()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await SeedRevokedAsync(h, f);
        await using (var db = h.CreateContext())
        {
            await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(x => x.SetProperty(r => r.RemovedAt, f.Clock.GetUtcNow()));
        }

        var overview = await Overview(h, f).GetAsync(default);

        Assert.Empty(overview.Runners);
        Assert.Empty(overview.Removed);
    }

    [Fact]
    public async Task TheSerialisedOverview_HasNoNewField_AndNoRemovedRunner()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await SeedRevokedAsync(h, f);
        await GpuRunnerServiceTests.MakeSiteAdminAsync(h, h.Owner);
        await Service(h, f).RemoveAsync(runner.Id);

        var json = JsonSerializer.Serialize(await Overview(h, f).GetAsync(default), JsonSerializerOptions.Web);

        using var document = JsonDocument.Parse(json);
        Assert.Equal(["generatedAt", "isAppAdmin", "runners"], document.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.DoesNotContain("old GPU", json);
    }

    [Fact]
    public async Task Remove_IsRefused_ForALiveRunner_AndForAnUnknownOne()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("live", walls: h.WallId);
        await GpuRunnerServiceTests.MakeSiteAdminAsync(h, h.Owner);

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => Service(h, f).RemoveAsync(runner.Id));
        Assert.Equal("Revoke the runner first.", refused.Message);
        await Assert.ThrowsAsync<UserFacingException>(() => Service(h, f).RemoveAsync(Guid.NewGuid()));
        await AssertNotRemovedAsync(h);
    }

    [Fact]
    public async Task Remove_IsRefused_ForTheOwner_AKiosk_AndAnApiKeySession()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await SeedRevokedAsync(h, f);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(h, f).RemoveAsync(runner.Id));

        await GpuRunnerServiceTests.MakeSiteAdminAsync(h, h.Owner);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(_ => h.WallId);
        var session = Substitute.For<IApiKeySessionContext>();
        session.IsApiKeySession.Returns(true);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service(h, f, kiosk).RemoveAsync(runner.Id));
        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(() => Service(h, f, session: session).RemoveAsync(runner.Id));
        await AssertNotRemovedAsync(h);
    }

    private static async Task AssertNotRemovedAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        Assert.Null((await db.GpuRunners.SingleAsync()).RemovedAt);
    }

    /// <summary>The owner's runner with a claimed job and a failure, then marked revoked (the job still names it).</summary>
    private static async Task<(GpuRunner Runner, Guid JobId)> SeedRevokedAsync(WallTestHarness h, RunnerFixture f)
    {
        var (runner, _) = await f.AddRunnerAsync("old GPU", walls: h.WallId);
        var job = await f.AddJobAsync(h.WallId);
        await f.Queue.TryClaimAsync(runner, null, default);
        await using var db = h.CreateContext();
        db.GpuRunnerFailures.Add(new GpuRunnerFailure
        {
            RunnerId = runner.Id, JobId = job.Id, WallId = h.WallId, At = f.Clock.GetUtcNow(), Reason = "out of memory",
        });
        await db.SaveChangesAsync();
        await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(x => x.SetProperty(r => r.RevokedAt, f.Clock.GetUtcNow()));
        return (runner, job.Id);
    }

    private static GpuRunnerService Service(
        WallTestHarness h, RunnerFixture f, IKioskContext? kiosk = null, IApiKeySessionContext? session = null) =>
        new(h.DbContextFactory, h.CurrentUser, f.Queue, f.NewRecognitionQueue(), NullLogger<GpuRunnerService>.Instance, kiosk, session);

    private static GpuRunnerOverviewService Overview(WallTestHarness h, RunnerFixture f) =>
        new(h.DbContextFactory, h.CurrentUser, f.Queue, new JobProgressReader(h.RootContextFactory, clock: f.Clock, runnerQueue: f.Queue), null, f.Clock);
}
