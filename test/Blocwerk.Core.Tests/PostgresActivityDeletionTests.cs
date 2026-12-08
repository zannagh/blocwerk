// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Activities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.ActivityDeletionScenario;

namespace Blocwerk.Core.Tests;

/// <summary>An attempt logged from another device while its activity is deleted is never left detached.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresActivityDeletionTests
{
    private static readonly TimeSpan LongEnoughToFinishIfNotBlocked = TimeSpan.FromSeconds(2);

    [PostgresFact]
    public async Task AnAttemptStillBeingLogged_IsWaitedFor_AndDeletedWithTheActivity()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var boulder = await BoulderAsync(h);
        var activity = await FullActivityAsync(h, h.Owner.Id, boulder);
        await using var other = h.CreateContext();
        await using var logging = await other.Database.BeginTransactionAsync();
        other.Attempts.Add(Late(h, boulder, activity));
        await other.SaveChangesAsync();

        var deletion = Task.Run(() => Service(h, h.Owner).DeleteAsync(activity));
        Assert.NotSame(deletion, await Task.WhenAny(deletion, Task.Delay(LongEnoughToFinishIfNotBlocked)));
        await logging.CommitAsync();

        Assert.True(await deletion);
        await AssertNoAttemptLeftAsync(h);
    }

    [PostgresFact]
    public async Task AnAttemptLoggedAfterTheDeleteStarted_Waits_ThenFails()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var boulder = await BoulderAsync(h);
        var activity = await FullActivityAsync(h, h.Owner.Id, boulder);
        var pause = new PauseBeforeSave(h.DbContextFactory.ConnectionString);
        var service = new ActivityDeletionService(
            pause, MeProfileControllerTests.RealCurrentUser(h, h.Owner), NullLogger<ActivityDeletionService>.Instance);

        var deletion = Task.Run(() => service.DeleteAsync(activity));
        await pause.Reached.WaitAsync(TimeSpan.FromSeconds(30));
        var insert = Task.Run(async () =>
        {
            await using var db = h.CreateContext();
            db.Attempts.Add(Late(h, boulder, activity));
            await db.SaveChangesAsync();
        });
        var first = await Task.WhenAny(insert, Task.Delay(LongEnoughToFinishIfNotBlocked));
        pause.Release();

        Assert.NotSame(insert, first);
        Assert.True(await deletion);
        await Assert.ThrowsAsync<DbUpdateException>(() => insert);
        await AssertNoAttemptLeftAsync(h);
    }

    private static Attempt Late(WallTestHarness h, Guid boulder, Guid activity) => new()
    {
        UserId = h.Owner.Id, BoulderId = boulder, ActivityId = activity, Type = AttemptType.Attempt, Timestamp = DateTimeOffset.UtcNow,
    };

    private static async Task AssertNoAttemptLeftAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        Assert.Equal(0, await db.Attempts.CountAsync(a => a.UserId == h.Owner.Id));
    }
}
