// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>A runner fixture whose queue wakes the installation's scan computer through <see cref="FakeWakeHookHandler"/>.</summary>
internal sealed class WakeRig : IDisposable
{
    private WakeRig(WallTestHarness harness, RunnerFixture fixture, HttpRunnerWaker waker, FakeWakeHookHandler hook)
    {
        Harness = harness;
        Fixture = fixture;
        Waker = waker;
        Hook = hook;
    }

    public static RunnerWakeOptions DefaultOptions { get; } = new()
    {
        Enabled = true, Url = new Uri("https://wake.test/hook"), Token = "test-token", Timeout = TimeSpan.FromMilliseconds(200),
    };

    public WallTestHarness Harness { get; }

    public RunnerFixture Fixture { get; }

    public HttpRunnerWaker Waker { get; }

    public FakeWakeHookHandler Hook { get; }

    /// <summary>The installation's scan computer (owned and shared by a site admin), once <see cref="AddInstallationRunnerAsync"/> ran.</summary>
    public GpuRunner? Runner { get; private set; }

    public static async Task<WakeRig> CreateAsync(RunnerWakeOptions? options = null)
    {
        var harness = new WallTestHarness();
        HttpRunnerWaker? waker = null;
        var hook = new FakeWakeHookHandler();
        var fixture = await RunnerFixture.CreateAsync(harness, waker: clock =>
        {
            var o = options ?? DefaultOptions;
            waker = NewWaker(harness, o, hook, clock);
            return waker;
        });
        return new WakeRig(harness, fixture, waker!, hook);
    }

    /// <summary>A waker over <paramref name="harness"/>'s database calling <paramref name="hook"/> (also: one after a restart).</summary>
    public static HttpRunnerWaker NewWaker(WallTestHarness harness, RunnerWakeOptions options, FakeWakeHookHandler hook, TimeProvider clock) => new(
        harness.RootContextFactory,
        options,
        new RunnerWakeHook(new FakeHttpClientFactory(hook), options, "https://blocwerk.test", NullLogger<RunnerWakeHook>.Instance),
        NullLogger<HttpRunnerWaker>.Instance,
        clock);

    /// <summary>The installation's scan computer, last seen <paramref name="ago"/> before now (offline unless that is under a minute).</summary>
    public async Task<GpuRunner> AddInstallationRunnerAsync(TimeSpan ago)
    {
        var admin = await ScanRunnerSet.UserAsync(Harness, "site-admin", IdentityRole.Admin);
        var (runner, _) = await Fixture.AddRunnerAsync("scan computer", shared: true, ownerId: admin.Id);
        await ScanJobSeed.CanProcessScansAsync(Harness, runner);
        await Fixture.MarkOnlineAsync(runner, Fixture.Clock.GetUtcNow() - ago);
        Runner = runner;
        return runner;
    }

    /// <summary>The installation's runner calls now.</summary>
    public Task SeenNowAsync() => Fixture.MarkOnlineAsync(Runner!, Fixture.Clock.GetUtcNow());

    /// <summary>Moves the clock by <paramref name="by"/> and sweeps once.</summary>
    public async Task SweepAfterAsync(TimeSpan by)
    {
        Fixture.Clock.Advance(by);
        await Fixture.Queue.SweepAsync(CancellationToken.None);
    }

    public Task SweepAsync() => SweepAfterAsync(TimeSpan.Zero);

    /// <summary>Sweeps every 15 s for <paramref name="span"/>, <paramref name="runners"/> (default: the installation's) calling each time.</summary>
    public async Task StaysOnlineAsync(TimeSpan span, params GpuRunner[] runners)
    {
        for (var at = TimeSpan.Zero; at < span; at += TimeSpan.FromSeconds(15))
        {
            Fixture.Clock.Advance(TimeSpan.FromSeconds(15));
            foreach (var runner in runners.Length > 0 ? runners : [Runner!])
            {
                await Fixture.MarkOnlineAsync(runner, Fixture.Clock.GetUtcNow());
            }

            await Fixture.Queue.SweepAsync(CancellationToken.None);
        }
    }

    /// <summary>The job's waiting line now.</summary>
    public async Task<string?> StageAsync(GpuJob job)
    {
        await using var db = Harness.CreateContext();
        return await db.GpuJobs.Where(j => j.Id == job.Id).Select(j => j.Stage).SingleAsync();
    }

    /// <summary>Puts the job in <paramref name="status"/>, held by <paramref name="runner"/> (with a lease that does not run out).</summary>
    public async Task SetJobAsync(GpuJob job, GpuJobStatus status, GpuRunner? runner = null)
    {
        var now = Fixture.Clock.GetUtcNow();
        await using var db = Harness.CreateContext();
        await db.GpuJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(s => s
            .SetProperty(j => j.Status, status)
            .SetProperty(j => j.ClaimedByRunnerId, runner == null ? null : runner.Id)
            .SetProperty(j => j.ClaimedAt, now)
            .SetProperty(j => j.LeaseExpiresAt, now.AddDays(1))
            .SetProperty(j => j.CompletedAt, status == GpuJobStatus.Succeeded ? now : null));
    }

    public void Dispose()
    {
        Fixture.Dispose();
        Harness.Dispose();
    }
}
