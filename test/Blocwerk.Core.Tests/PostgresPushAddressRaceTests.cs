// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Apns;
using Blocwerk.Core.Tests.Apns;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>On a real database: two saves of the same new push address at the same moment, neither refused by the unique index.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresPushAddressRaceTests
{
    [PostgresFact]
    public async Task ABrowsersEndpoint()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await h.SeedWallAsync(holdCount: 0);
        var pause = new PauseBeforeSave(h.DbContextFactory.ConnectionString);
        var push = new PushNotificationService(
            new InterceptingRootDbContextFactory(h.DbContextFactory.ConnectionString, pause), new PushSendQueue(), new VapidOptions(), new ApnsSendQueue(),
            new ApnsOptions(), NullLogger<PushNotificationService>.Instance);

        await BothAsync(pause, i => push.SaveSubscriptionAsync(h.Owner.Id, "https://push.test/one", $"p256dh-{i}", $"auth-{i}", null));

        Assert.Equal(0, pause.Refused);
        await using var db = h.CreateContext();
        Assert.Equal("p256dh-1", (await db.PushSubscriptions.SingleAsync()).P256dh);
    }

    /// <summary>The same phone, signed in twice: the token belongs to the key that came last.</summary>
    [PostgresFact]
    public async Task APhonesToken()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await h.SeedWallAsync(holdCount: 0);
        Guid[] keys;
        await using (var db = h.CreateContext())
        {
            var owner = await db.Users.SingleAsync(u => u.Id == h.Owner.Id);
            keys = [ApnsTestData.AddDeviceKey(db, owner).Id, ApnsTestData.AddDeviceKey(db, owner).Id];
            await db.SaveChangesAsync();
        }

        var pause = new PauseBeforeSave(h.DbContextFactory.ConnectionString);
        var registry = new ApnsDeviceRegistry(new InterceptingRootDbContextFactory(h.DbContextFactory.ConnectionString, pause));

        await BothAsync(pause, i => registry.RegisterAsync(h.Owner.Id, keys[i], ApnsTestData.Token(1), ApnsEnvironment.Production, null, default));

        Assert.Equal(0, pause.Refused);
        await using var after = h.CreateContext();
        Assert.Equal(keys[1], (await after.ApnsDevices.SingleAsync()).ApiKeyId);
    }

    // The first stops right before its insert. The second then has a second to get as far, which it must not: it waits for the first.
    private static async Task BothAsync(PauseBeforeSave pause, Func<int, Task> save)
    {
        var first = Task.Run(() => save(0));
        await pause.Reached.WaitAsync(TimeSpan.FromSeconds(30));
        var second = Task.Run(() => save(1));
        await Task.Delay(TimeSpan.FromSeconds(1));
        pause.Release();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30));
    }
}
