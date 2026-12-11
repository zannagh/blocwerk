// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Services.Apns;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Apns;

/// <summary>One queued send through <see cref="ApnsDelivery"/>: dead tokens removed, retries, a renewed provider token.</summary>
public sealed class ApnsDeliveryTests
{
    private static readonly TimeSpan[] NoWait = [TimeSpan.Zero, TimeSpan.Zero];

    [Theory]
    [InlineData(HttpStatusCode.Gone, "Unregistered")]
    [InlineData(HttpStatusCode.BadRequest, "BadDeviceToken")]
    public async Task ADeadToken_IsRemoved_AndOnlyThatOne(HttpStatusCode status, string reason)
    {
        using var h = new WallTestHarness();
        var (dead, alive) = await SeedTwoDevicesAsync(h);
        var apple = new ScriptedApple((status, reason));

        var outcome = await Delivery(h, apple).DeliverAsync(ApnsTestData.Job(dead.Id, dead.Token), CancellationToken.None);

        Assert.Equal(ApnsOutcome.Unregistered, outcome);
        await using var db = h.CreateContext();
        Assert.Equal([alive.Id], await db.ApnsDevices.Select(d => d.Id).ToListAsync());
    }

    [Fact]
    public async Task ADeadOldToken_LeavesTheRowAlone_AfterTheAppRegisteredANewOne()
    {
        using var h = new WallTestHarness();
        var (device, _) = await SeedTwoDevicesAsync(h);
        var oldToken = device.Token;
        await using (var db = h.CreateContext())
        {
            await db.ApnsDevices.Where(d => d.Id == device.Id).ExecuteUpdateAsync(x => x.SetProperty(d => d.Token, ApnsTestData.Token(3)));
        }

        var apple = new ScriptedApple((HttpStatusCode.Gone, "Unregistered"));
        var outcome = await Delivery(h, apple).DeliverAsync(ApnsTestData.Job(device.Id, oldToken), CancellationToken.None);

        Assert.Equal(ApnsOutcome.Unregistered, outcome);
        await using var check = h.CreateContext();
        Assert.Equal(ApnsTestData.Token(3), (await check.ApnsDevices.SingleAsync(d => d.Id == device.Id)).Token);
    }

    [Fact]
    public async Task AThrottledSend_IsTriedAgain_UntilItGoesThrough()
    {
        using var h = new WallTestHarness();
        var (device, _) = await SeedTwoDevicesAsync(h);
        var apple = new ScriptedApple((HttpStatusCode.TooManyRequests, "TooManyRequests"), (HttpStatusCode.ServiceUnavailable, null));

        var outcome = await Delivery(h, apple).DeliverAsync(ApnsTestData.Job(device.Id, device.Token), CancellationToken.None);

        Assert.Equal(ApnsOutcome.Delivered, outcome);
        Assert.Equal(3, apple.Requests.Count);
    }

    [Fact]
    public async Task RetriesEnd_AfterTheConfiguredWaits_AndTheTokenStays()
    {
        using var h = new WallTestHarness();
        var (device, _) = await SeedTwoDevicesAsync(h);
        var apple = new ScriptedApple(
            (HttpStatusCode.InternalServerError, null), (HttpStatusCode.InternalServerError, null), (HttpStatusCode.InternalServerError, null), (HttpStatusCode.OK, null));

        var outcome = await Delivery(h, apple).DeliverAsync(ApnsTestData.Job(device.Id, device.Token), CancellationToken.None);

        Assert.Equal(ApnsOutcome.Retry, outcome);
        Assert.Equal(3, apple.Requests.Count);
        await using var db = h.CreateContext();
        Assert.Equal(2, await db.ApnsDevices.CountAsync());
    }

    [Fact]
    public async Task AnExpiredProviderToken_IsMadeAgainOnce()
    {
        using var h = new WallTestHarness();
        var (device, _) = await SeedTwoDevicesAsync(h);
        var apple = new ScriptedApple(
            (HttpStatusCode.Forbidden, "ExpiredProviderToken"), (HttpStatusCode.Forbidden, "ExpiredProviderToken"), (HttpStatusCode.OK, null));

        var outcome = await Delivery(h, apple).DeliverAsync(ApnsTestData.Job(device.Id, device.Token), CancellationToken.None);

        Assert.Equal(ApnsOutcome.ProviderTokenExpired, outcome);
        Assert.Equal(2, apple.Requests.Count);
        var bearers = apple.Requests.Select(r => r.Request.Headers.Authorization!.Parameter).ToList();
        Assert.NotEqual(bearers[0], bearers[1]);
    }

    [Fact]
    public async Task DefaultRetries_AreTwo_After2And10Seconds()
    {
        using var h = new WallTestHarness();
        var (client, token) = ApnsTestData.Client(new ScriptedApple());
        var delivery = new ApnsDelivery(client, token, h.RootContextFactory, NullLogger.Instance);

        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10)], delivery.RetryDelays);
    }

    private static ApnsDelivery Delivery(WallTestHarness h, ScriptedApple apple)
    {
        var (client, token) = ApnsTestData.Client(apple);
        return new ApnsDelivery(client, token, h.RootContextFactory, NullLogger.Instance, NoWait);
    }

    private static async Task<(Entities.ApnsDevice First, Entities.ApnsDevice Second)> SeedTwoDevicesAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        await using var db = h.CreateContext();
        var owner = await db.Users.SingleAsync(u => u.Id == h.Owner.Id);
        var first = ApnsTestData.AddDevice(db, ApnsTestData.AddDeviceKey(db, owner), seed: 1);
        var second = ApnsTestData.AddDevice(db, ApnsTestData.AddDeviceKey(db, owner), seed: 2);
        await db.SaveChangesAsync();
        return (first, second);
    }
}
