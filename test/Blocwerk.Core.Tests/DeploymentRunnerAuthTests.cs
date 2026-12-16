// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.DeploymentRunnerSupport;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Each key names its own scope only: a user's <c>bwr_</c> key its runner, the instance key the instance runner, the deployment
/// key the deployment runner. The deployment runner keeps the 3D kinds it reports; the instance runner stays recognition-only.
/// </summary>
public class DeploymentRunnerAuthTests
{
    [Fact]
    public async Task EachKey_AuthenticatesAsItsOwnScope()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var recognition = RecognitionOptions(RecognitionApiSupport.InstanceKey);
        var deployment = await RegisterAsync(f, Enabled(), recognition);
        var instance = await RegisterInstanceAsync(f, recognition);
        var (owned, ownedKey) = await f.AddRunnerAsync("pc", walls: h.WallId);

        var byDeploymentKey = await f.Queue.AuthenticateAsync(Key, CancellationToken.None);
        var byInstanceKey = await f.Queue.AuthenticateAsync(RecognitionApiSupport.InstanceKey, CancellationToken.None);
        var byOwnedKey = await f.Queue.AuthenticateAsync(ownedKey, CancellationToken.None);

        Assert.Equal((deployment!.Id, RunnerScope.Deployment), (byDeploymentKey!.Id, byDeploymentKey.Scope));
        Assert.Equal((instance!.Id, RunnerScope.Instance), (byInstanceKey!.Id, byInstanceKey.Scope));
        Assert.Equal((owned.Id, RunnerScope.Owned), (byOwnedKey!.Id, byOwnedKey.Scope));
    }

    [Fact]
    public async Task UnknownKey_AuthenticatesAsNothing()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        await RegisterAsync(f, Enabled());

        Assert.Null(await f.Queue.AuthenticateAsync("deployment-key-for-tests-0123456789abcdefghiX", CancellationToken.None));
        Assert.Null(await f.Queue.AuthenticateAsync(GpuRunnerTokens.Create().Token, CancellationToken.None));
    }

    [Fact]
    public async Task UserShapedKey_NeverNamesTheDeploymentRunner()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var row = await RegisterAsync(f, Enabled());
        var userShaped = GpuRunnerTokens.Create().Token;
        await SetKeyHashAsync(h, row!.Id, GpuRunnerTokens.Hash(userShaped));

        Assert.Null(await f.Queue.AuthenticateAsync(userShaped, CancellationToken.None));
    }

    [Fact]
    public async Task NonUserShapedKey_NeverNamesAnOwnedRunner()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (owned, _) = await f.AddRunnerAsync("pc", walls: h.WallId);
        await SetKeyHashAsync(h, owned.Id, GpuRunnerTokens.Hash(Key));

        Assert.Null(await f.Queue.AuthenticateAsync(Key, CancellationToken.None));
    }

    [Fact]
    public async Task Hello_DeploymentRunnerKeepsThe3DKinds()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runner = (await RegisterAsync(f, Enabled()))!;

        var accepted = await f.Queue.HelloAsync(runner, Hello(), CancellationToken.None);

        Assert.Equal(
            [RunnerCapabilities.Splat, RunnerCapabilities.Textures, RunnerCapabilities.SplatPrepare, RunnerCapabilities.ProcessScan, RecognitionKinds.DetectHolds],
            accepted);
    }

    [Fact]
    public async Task Hello_InstanceRunnerStaysRecognitionOnly()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runner = (await RegisterInstanceAsync(f, RecognitionOptions(RecognitionApiSupport.InstanceKey)))!;

        var accepted = await f.Queue.HelloAsync(runner, Hello(), CancellationToken.None);

        Assert.Equal([RecognitionKinds.DetectHolds], accepted);
    }

    private static RunnerHello Hello() => new(
        "1.0", "RTX", 24_000, "max", 20_000, "linux", null, "gsplat",
        Capabilities: [RunnerCapabilities.Splat, RunnerCapabilities.Textures, RunnerCapabilities.SplatPrepare, RunnerCapabilities.ProcessScan, RecognitionKinds.DetectHolds]);

    private static async Task SetKeyHashAsync(WallTestHarness h, Guid runnerId, string hash)
    {
        await using var db = h.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runnerId).ExecuteUpdateAsync(s => s.SetProperty(r => r.KeyHash, hash));
    }
}
