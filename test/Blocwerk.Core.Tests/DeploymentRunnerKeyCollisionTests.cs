// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using static Blocwerk.Core.Tests.DeploymentRunnerSupport;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A key never names two runners, however the instance key is supplied (the key file included) and in whichever order the
/// two start-up registrations run: the instance runner keeps a contested key, the deployment runner is refused, and the app
/// still starts.
/// </summary>
public sealed class DeploymentRunnerKeyCollisionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"blocwerk-deployment-key-{Guid.NewGuid():N}");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task KeyFileHoldsTheDeploymentKey_NoInstanceRowYet_TheInstanceRunnerGetsIt(bool deploymentFirst)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var recognition = KeyFile(Key);

        await StartAsync(f, Enabled(), recognition, deploymentFirst);

        await AssertInstanceHoldsAsync(f, Key);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task KeyFileChangesToTheDeploymentKey_TheInstanceRunnerTakesItOver(bool deploymentFirst)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var recognition = KeyFile(RecognitionApiSupport.InstanceKey);
        await StartAsync(f, Enabled(), recognition, deploymentFirst);
        Assert.Equal(RunnerScope.Deployment, (await f.Queue.AuthenticateAsync(Key, CancellationToken.None))?.Scope);

        await File.WriteAllTextAsync(recognition.InstanceKeyFile!, Key);
        await StartAsync(f, Enabled(), recognition, deploymentFirst);

        await AssertInstanceHoldsAsync(f, Key);
        Assert.Null(await f.Queue.AuthenticateAsync(RecognitionApiSupport.InstanceKey, CancellationToken.None));
    }

    [Fact]
    public async Task InstanceRegistration_TakesItsKeyFromTheDeploymentRow_AndHandsBackItsJobs()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var deployment = await RegisterAsync(f, Enabled());
        var job = await HeldJobAsync(f, deployment!.Id);

        // Only the instance registration runs (the deployment check never saw the key): it must not throw.
        await RegisterInstanceAsync(f, RecognitionOptions(Key));

        await AssertInstanceHoldsAsync(f, Key);
        Assert.Equal(GpuJobStatus.Queued, (await JobAsync(f, job.Id)).Status);
    }

    [Fact]
    public async Task InstanceKeyHeldByAnOwnedRunner_RefusesTheInstanceRunner_AndTheOwnedRunnerKeepsIt()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (owned, ownedKey) = await f.AddRunnerAsync("pc", walls: h.WallId);

        var instance = await RegisterInstanceAsync(f, new RecognitionQueueOptions { InstanceKeyHash = GpuRunnerTokens.Hash(ownedKey) });

        Assert.True(instance is null || instance.RevokedAt is not null);
        Assert.Equal(owned.Id, (await f.Queue.AuthenticateAsync(ownedKey, CancellationToken.None))?.Id);
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task StartAsync(
        RunnerFixture f, DeploymentRunnerOptions deployment, RecognitionQueueOptions recognition, bool deploymentFirst)
    {
        if (deploymentFirst)
        {
            await RegisterAsync(f, deployment, recognition);
            await RegisterInstanceAsync(f, recognition);
        }
        else
        {
            await RegisterInstanceAsync(f, recognition);
            await RegisterAsync(f, deployment, recognition);
        }
    }

    private static async Task AssertInstanceHoldsAsync(RunnerFixture f, string key)
    {
        var deployment = await RowAsync(f, RunnerScope.Deployment);
        Assert.True(deployment is null || (deployment.RevokedAt is not null && deployment.KeyHash != GpuRunnerTokens.Hash(key)));
        Assert.Equal(RunnerScope.Instance, (await f.Queue.AuthenticateAsync(key, CancellationToken.None))?.Scope);
    }

    /// <summary>Recognition options without a configured key, whose key file holds <paramref name="key"/>.</summary>
    private RecognitionQueueOptions KeyFile(string key)
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "instance.key");
        File.WriteAllText(path, key);
        return new RecognitionQueueOptions { InstanceKeyFile = path };
    }
}
