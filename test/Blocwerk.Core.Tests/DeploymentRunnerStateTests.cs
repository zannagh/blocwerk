// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;
using static Blocwerk.Core.Tests.DeploymentRunnerSupport;

namespace Blocwerk.Core.Tests;

/// <summary>The deployment runner's read-only state on the runner pages: none without it, then online, busy, paused, offline.</summary>
public class DeploymentRunnerStateTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task TheState_FollowsTheRunner_AndIsNullWithoutOne()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        Assert.Null(await f.Queue.DeploymentRunnerStateAsync(None));

        var deployment = await OnlineAsync(f);
        var idle = await f.Queue.DeploymentRunnerStateAsync(None);
        Assert.Equal((DeploymentRunnerOptions.DefaultName, true, false, false), (idle!.Name, idle.Online, idle.Paused, idle.Busy));

        await f.AddJobAsync(h.WallId);
        await f.Queue.TryClaimAsync(deployment, null, None);
        Assert.True((await f.Queue.DeploymentRunnerStateAsync(None))!.Busy);

        await PauseAsync(f, deployment);
        Assert.True((await f.Queue.DeploymentRunnerStateAsync(None))!.Paused);

        f.Clock.Advance(TimeSpan.FromHours(1));
        Assert.False((await f.Queue.DeploymentRunnerStateAsync(None))!.Online);
    }
}
