// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// A create job (a scan of a wall without a model) goes only to a runner that names <c>process-scan-create</c> besides
/// <c>process-scan</c>: a runner from before create jobs never gets one, as the wall's own runner or as the installation's,
/// and still takes update jobs.
/// </summary>
public class ScanCreateClaimTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData("own")]
    [InlineData("installation")]
    public async Task OnlyARunnerThatCreates_ClaimsACreateJob(string claimer)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, claimer == "own" ? "online" : "none");
        var runner = runners[claimer];
        var job = await ScanJobSeed.AddAsync(f, h.WallId, create: true);

        Assert.Null(await f.Queue.TryClaimAsync(runner, null, None));
        await ScanJobSeed.CanProcessScansAsync(h, runner, "splat,process-scan,process-scan-create");

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(runner, null, None))?.Id);
    }

    [Fact]
    public async Task ARunnerThatCannotCreate_SkipsTheCreateJob_AndTakesTheUpdateJobBehindIt()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "none");
        var other = await f.AddWallAsync("second wall");
        await ScanJobSeed.AddAsync(f, h.WallId, create: true);
        var update = await ScanJobSeed.AddAsync(f, other);

        Assert.Equal(update.Id, (await f.Queue.TryClaimAsync(runners["installation"], null, None))?.Id);
    }

    [Fact]
    public void TheHelloKeepsTheCreateCapability_AndOnlyItAllowsACreateJob()
    {
        var create = Job(GpuJobKind.ProcessScan, Guid.Empty);
        var update = Job(GpuJobKind.ProcessScan, Guid.NewGuid());
        var stored = RunnerCapabilities.Store([" Process-Scan ", "process-scan-create", "unknown"]);

        Assert.Equal("process-scan,process-scan-create", stored);
        Assert.Equal((true, true), (RunnerCapabilities.AllowsJob(stored, create), RunnerCapabilities.AllowsJob(stored, update)));
        Assert.Equal((false, true), (RunnerCapabilities.AllowsJob("process-scan", create), RunnerCapabilities.AllowsJob("process-scan", update)));
        Assert.False(RunnerCapabilities.AllowsJob("process-scan-create", create));
        Assert.False(RunnerCapabilities.IsScanCreate(Job(GpuJobKind.Splat, Guid.Empty)));
    }

    private static GpuJob Job(GpuJobKind kind, Guid modelId) =>
        new() { Kind = kind, GeometryModelId = modelId, BundlePath = "b.zip", BundleSha256 = new string('0', 64), PreparedPath = "b.zip" };
}
