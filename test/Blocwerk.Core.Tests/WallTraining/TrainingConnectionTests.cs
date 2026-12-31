// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>
/// Who is signed in may be read on a database connection of its own, so it is asked before a transaction begins: whoever
/// holds one connection and waits for a second can wait for somebody who does the same.
/// </summary>
public sealed class TrainingConnectionTests : IDisposable
{
    private readonly WallTestHarness h = new();
    private readonly OpenTransactions transactions = new();
    private readonly List<int> openWhenAsked = [];

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task WhoIsSignedIn_IsAskedBeforeTheTransaction()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var confirmed = await s.ReadyAsync(1);
        var deleted = await s.ReadyAsync(2);
        var stamp = await s.StampAsync(confirmed);
        var contexts = new InterceptedDbContextFactory(h.DbContextFactory.ConnectionString, [transactions]);
        var bundles = new TrainingBundleService(contexts, Gate(), new TrainingQuota(s.Settings), s.Store, s.Slots, s.Confirms, NullLogger<TrainingBundleService>.Instance);
        var projects = new TrainingProjectService(
            contexts, Gate(), new TrainingQuota(s.Settings), new TrainingImageIntake(s.Settings), s.Store, s.Slots,
            NullLogger<TrainingProjectService>.Instance);

        await bundles.ConfirmAsync(confirmed, stamp);
        Assert.True(await bundles.WithdrawAsync(confirmed));
        Assert.True(await projects.DeleteAsync(deleted));
        await projects.CreateAsync(DrawnPhoto.Jpeg(3));

        Assert.True(transactions.Begun >= 4);
        Assert.True(openWhenAsked.Count >= 4);
        Assert.All(openWhenAsked, open => Assert.Equal(0, open));
    }

    [Fact]
    public async Task AnAccountSwitchedOffAfterThePersonWasRead_IsStillRefused()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        var stamp = await s.StampAsync(id);
        var bundles = new TrainingBundleService(
            h.DbContextFactory, Gate(SwitchOffAsync), new TrainingQuota(s.Settings), s.Store, s.Slots, s.Confirms, NullLogger<TrainingBundleService>.Instance);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => bundles.ConfirmAsync(id, stamp));

        async Task SwitchOffAsync()
        {
            await using var db = h.CreateContext();
            await db.TrainingAccesses.Where(a => a.UserId == s.Trainer.Id).ExecuteDeleteAsync();
        }
    }

    private TrainingGate Gate(Func<Task>? meanwhile = null)
    {
        var user = Substitute.For<ICurrentUserService>();
        user.GetCurrentUserAsync().Returns(async _ =>
        {
            openWhenAsked.Add(transactions.Now);
            if (meanwhile is not null)
            {
                await meanwhile();
            }

            return h.ActingUser!;
        });
        return new TrainingGate(user);
    }
}
