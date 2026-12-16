// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.DeploymentRunnerSupport;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The deployment runner's row follows the configuration: created, re-keyed, revoked when it is off (handing back what it
/// held), and refused when its key is the instance runner's.
/// </summary>
public class DeploymentRunnerRegistrationTests
{
    [Fact]
    public async Task Enabled_CreatesOneOwnerlessRowWithTheKeysHashAndName()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);

        var row = await RegisterAsync(f, new DeploymentRunnerOptions { Enabled = true, Name = "Rack GPU", KeyHash = GpuRunnerTokens.Hash(Key) });

        Assert.NotNull(row);
        Assert.Null(row.OwnerUserId);
        Assert.Null(row.RevokedAt);
        Assert.Equal("Rack GPU", row.Name);
        Assert.Equal(GpuRunnerTokens.Hash(Key), row.KeyHash);
    }

    [Fact]
    public async Task NewKey_ReKeysTheSameRow_AndTheOldKeyStopsWorking()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        const string newKey = "deployment-key-rotated-abcdefghij0123456789";
        var first = await RegisterAsync(f, Enabled());

        var second = await RegisterAsync(f, Enabled(newKey));

        Assert.Equal(first!.Id, second!.Id);
        Assert.Null(await f.Queue.AuthenticateAsync(Key, CancellationToken.None));
        Assert.Equal(first.Id, (await f.Queue.AuthenticateAsync(newKey, CancellationToken.None))?.Id);
    }

    [Theory]
    [InlineData("off")]
    [InlineData("no key")]
    [InlineData("refused key")]
    public async Task OffWithoutKeyOrRefusedKey_RevokesTheRow_AndTheKeyStopsWorking(string state)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        await RegisterAsync(f, Enabled());
        var options = state switch
        {
            "off" => new DeploymentRunnerOptions { Enabled = false, KeyHash = GpuRunnerTokens.Hash(Key) },
            "no key" => new DeploymentRunnerOptions { Enabled = true },
            _ => new DeploymentRunnerOptions { Enabled = true, KeyRefused = "too short" },
        };

        var row = await RegisterAsync(f, options);

        Assert.NotNull(row!.RevokedAt);
        Assert.NotEqual(GpuRunnerTokens.Hash(Key), row.KeyHash);
        Assert.Null(await f.Queue.AuthenticateAsync(Key, CancellationToken.None));
    }

    [Fact]
    public async Task Disabling_HandsAHeldJobBackToTheQueueForFree()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runner = await RegisterAsync(f, Enabled());
        var job = await HeldJobAsync(f, runner!.Id);

        await RegisterAsync(f, new DeploymentRunnerOptions { Enabled = false });

        var back = await JobAsync(f, job.Id);
        Assert.Equal(GpuJobStatus.Queued, back.Status);
        Assert.Null(back.ClaimedByRunnerId);
        Assert.Equal(0, back.FailureCount);
        Assert.Equal(0, back.LostLeaseCount);
    }

    [Fact]
    public async Task AlreadyRevokedRow_StillHandsBackWhatItHeld_AtTheNextStart()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runner = await RegisterAsync(f, Enabled());
        var job = await HeldJobAsync(f, runner!.Id);

        // A crash after the revoke was saved and before the jobs were handed back.
        await using (var db = h.CreateContext())
        {
            await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, f.Clock.GetUtcNow()));
        }

        await RegisterAsync(f, new DeploymentRunnerOptions { Enabled = false });

        var back = await JobAsync(f, job.Id);
        Assert.Equal(GpuJobStatus.Queued, back.Status);
        Assert.Null(back.ClaimedByRunnerId);
    }

    [Fact]
    public async Task KeyEqualToTheConfiguredInstanceKey_IsRefused()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var recognition = RecognitionOptions(RecognitionApiSupport.InstanceKey);

        var row = await RegisterAsync(f, Enabled(RecognitionApiSupport.InstanceKey), recognition);
        var instance = await RegisterInstanceAsync(f, recognition);

        Assert.True(row is null || row.RevokedAt is not null);
        Assert.Equal(instance!.Id, (await f.Queue.AuthenticateAsync(RecognitionApiSupport.InstanceKey, CancellationToken.None))?.Id);
    }

    [Fact]
    public async Task KeyEqualToTheStoredInstanceRunnersKey_IsRefused()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);

        // As with a key file: the instance row holds the key, the recognition options name none.
        var instance = await RegisterInstanceAsync(f, RecognitionOptions(RecognitionApiSupport.InstanceKey));
        var row = await RegisterAsync(f, Enabled(RecognitionApiSupport.InstanceKey), RecognitionOptions());

        Assert.True(row is null || row.RevokedAt is not null);
        var found = await f.Queue.AuthenticateAsync(RecognitionApiSupport.InstanceKey, CancellationToken.None);
        Assert.Equal(instance!.Id, found?.Id);
        Assert.Equal(RunnerScope.Instance, found?.Scope);
    }

    [Fact]
    public async Task InstanceGivenTheDeploymentsOldKey_TakesItOver_AtTheNextStart()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        await RegisterAsync(f, Enabled(RecognitionApiSupport.InstanceKey));

        // Next start: the same key is now also the instance key. Deployment first, then instance (the hosted order).
        var recognition = RecognitionOptions(RecognitionApiSupport.InstanceKey);
        var row = await RegisterAsync(f, Enabled(RecognitionApiSupport.InstanceKey), recognition);
        var instance = await RegisterInstanceAsync(f, recognition);

        Assert.NotNull(row!.RevokedAt);
        Assert.Equal(instance!.Id, (await f.Queue.AuthenticateAsync(RecognitionApiSupport.InstanceKey, CancellationToken.None))?.Id);
    }
}
