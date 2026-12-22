// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.DeviceLinks;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Apns;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Apns;

/// <summary>
/// Event to phone: the same recipients and opt-outs as Web Push reach the companion app's tokens, only through valid
/// device keys, and nothing is queued while no APNs key is configured.
/// </summary>
public sealed class ApnsFanOutTests
{
    [Fact]
    public async Task AWallNotice_GoesToTheOwnerAndEveryAdmin_NotToPlainMembers()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var admin = await h.AddMemberAsync("admin@test", WallRole.Admin);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var tokens = await GiveTokensAsync(h, h.Owner, admin, member);
        var queue = new ApnsSendQueue();

        await Service(h, queue).NotifyScanExpiringAsync(h.WallId, TimeSpan.FromDays(2));

        var jobs = await DrainAsync(queue);
        Assert.Equal(new[] { tokens[0], tokens[1] }.Order(), jobs.Select(j => j.Token).Order());
        using var payload = JsonDocument.Parse(jobs[0].PayloadJson);
        Assert.Equal($"/walls/{h.WallId}", payload.RootElement.GetProperty("url").GetString());
        Assert.Equal("https://blocwerk.test", payload.RootElement.GetProperty("instance").GetString());
        Assert.Equal($"wall-scan-expiring-{h.WallId}", jobs[0].CollapseId);
    }

    [Fact]
    public async Task TheServersOwnRunner_IsToldToTheAdmins_WhateverTheyTurnedOff()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var admin = await h.AddMemberAsync("admin@test", WallRole.Admin);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var tokens = await GiveTokensAsync(h, h.Owner, admin, member);
        await using (var db = h.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Id == h.Owner.Id)).DisabledNotifications = (NotificationType)int.MaxValue;
            await db.SaveChangesAsync();
        }

        var queue = new ApnsSendQueue();
        await Service(h, queue).NotifyServerRunnerStartedAsync(h.WallId);

        var jobs = await DrainAsync(queue);
        Assert.Equal(new[] { tokens[0], tokens[1] }.Order(), jobs.Select(j => j.Token).Order());
        Assert.Contains("under 3D runners", jobs[0].PayloadJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOptOut_IsHonoured_OnThePhoneToo()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await GiveTokensAsync(h, h.Owner);
        await using (var db = h.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Id == h.Owner.Id)).DisabledNotifications = NotificationType.WallModelReady;
            await db.SaveChangesAsync();
        }

        var queue = new ApnsSendQueue();
        await Service(h, queue).NotifyWallModelReadyAsync(h.WallId, h.Owner.Id);

        Assert.Empty(await DrainAsync(queue));
    }

    [Fact]
    public async Task ARevokedOrExpiredDeviceKey_GetsNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            var owner = await db.Users.SingleAsync(u => u.Id == h.Owner.Id);
            ApnsTestData.AddDevice(db, ApnsTestData.AddDeviceKey(db, owner, revokedAt: DateTimeOffset.UtcNow.AddDays(-1)), seed: 1);
            ApnsTestData.AddDevice(db, ApnsTestData.AddDeviceKey(db, owner, expiresAt: DateTimeOffset.UtcNow.AddDays(-1)), seed: 2);
            ApnsTestData.AddDevice(db, ApnsTestData.AddDeviceKey(db, owner, expiresAt: DateTimeOffset.UtcNow.AddDays(1)), seed: 3);
            await db.SaveChangesAsync();
        }

        var queue = new ApnsSendQueue();
        await Service(h, queue).NotifyWallModelReadyAsync(h.WallId, h.Owner.Id);

        Assert.Equal([ApnsTestData.Token(3)], (await DrainAsync(queue)).Select(j => j.Token));
    }

    [Fact]
    public async Task AnIdleExpiredDeviceKey_GetsNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var idleSince = DateTimeOffset.UtcNow - DeviceLinkPolicy.DeviceKeyIdleLifetime - TimeSpan.FromDays(1);
        await using (var db = h.CreateContext())
        {
            var owner = await db.Users.SingleAsync(u => u.Id == h.Owner.Id);
            var usedLongAgo = ApnsTestData.AddDeviceKey(db, owner);
            usedLongAgo.LastUsedAt = idleSince;
            ApnsTestData.AddDevice(db, usedLongAgo, seed: 1);
            var neverUsed = ApnsTestData.AddDeviceKey(db, owner);
            neverUsed.CreatedAt = idleSince;
            ApnsTestData.AddDevice(db, neverUsed, seed: 2);
            ApnsTestData.AddDevice(db, ApnsTestData.AddDeviceKey(db, owner), seed: 3);
            await db.SaveChangesAsync();
        }

        var queue = new ApnsSendQueue();
        await Service(h, queue).NotifyWallModelReadyAsync(h.WallId, h.Owner.Id);

        Assert.Equal([ApnsTestData.Token(3)], (await DrainAsync(queue)).Select(j => j.Token));
    }

    [Fact]
    public async Task AFailedApnsLookup_StillSendsTheWebPush()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            db.PushSubscriptions.Add(new PushSubscription { UserId = h.Owner.Id, Endpoint = "https://push.test/1", P256dh = "p", Auth = "a" });
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("DROP TABLE \"ApnsDevices\"");
        }

        var webQueue = new PushSendQueue();
        var vapid = new VapidOptions { Subject = "mailto:a@b.c", PublicKey = "pub", PrivateKey = "priv" };
        var service = new PushNotificationService(
            h.RootContextFactory,
            webQueue,
            vapid,
            new ApnsSendQueue(),
            ApnsTestData.ConfiguredOptions(),
            NullLogger<PushNotificationService>.Instance);

        await service.NotifyWallModelReadyAsync(h.WallId, h.Owner.Id);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var sends = webQueue.ReadAllAsync(timeout.Token).GetAsyncEnumerator();
        Assert.True(await sends.MoveNextAsync());
        Assert.Equal("https://push.test/1", sends.Current.Endpoint);
    }

    [Fact]
    public async Task AnAppOnlineNotice_ReachesAUserWithOnlyThePhoneApp()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var tokens = await GiveTokensAsync(h, h.Owner);
        var queue = new ApnsSendQueue();

        await Service(h, queue).NotifyAppOnlineAsync();

        Assert.Equal(tokens, (await DrainAsync(queue)).Select(j => j.Token));
    }

    [Fact]
    public async Task WithoutAnApnsKey_NothingIsQueued()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await GiveTokensAsync(h, h.Owner);
        var queue = new ApnsSendQueue();

        await Service(h, queue, new ApnsOptions()).NotifyWallModelReadyAsync(h.WallId, h.Owner.Id);

        Assert.Empty(await DrainAsync(queue));
    }

    [Fact]
    public async Task OnStaging_NothingIsQueued_EvenWithAKey()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await GiveTokensAsync(h, h.Owner);
        var options = ApnsTestData.ConfiguredOptions();
        options.Suppressed = true;
        var queue = new ApnsSendQueue();

        await Service(h, queue, options).NotifyWallModelReadyAsync(h.WallId, h.Owner.Id);

        Assert.Empty(await DrainAsync(queue));
    }

    [Fact]
    public async Task ACommentByAMember_ReachesTheSettersPhone_NotTheCommenters()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var commenter = await h.AddMemberAsync("commenter@test", WallRole.Member);
        var tokens = await GiveTokensAsync(h, h.Owner, commenter);
        var boulderId = await SeedBoulderAsync(h);
        var queue = new ApnsSendQueue();

        await Service(h, queue).NotifyCommentAsync(boulderId, commenter.Id);

        Assert.Equal([tokens[0]], (await DrainAsync(queue)).Select(j => j.Token));
    }

    [Theory]
    [InlineData(null, " sent Crimpy.")]
    [InlineData(2, " sent Crimpy, 2 laps.")]
    public async Task ASendOnACircuit_TellsTheSetterItsLaps_WhenStated(int? laps, string expected)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var climber = await h.AddMemberAsync("climber@test", WallRole.Member);
        await GiveTokensAsync(h, h.Owner);
        var boulderId = await SeedBoulderAsync(h);
        var queue = new ApnsSendQueue();

        await Service(h, queue).NotifyAscentAsync(boulderId, climber.Id, isFlash: false, laps);

        Assert.Contains(expected, Assert.Single(await DrainAsync(queue)).PayloadJson, StringComparison.Ordinal);
    }

    internal static PushNotificationService Service(WallTestHarness h, ApnsSendQueue queue, ApnsOptions? options = null) =>
        new(h.RootContextFactory, new PushSendQueue(), new VapidOptions(), queue, options ?? ApnsTestData.ConfiguredOptions(), NullLogger<PushNotificationService>.Instance);

    internal static async Task<List<string>> GiveTokensAsync(WallTestHarness h, params User[] users)
    {
        await using var db = h.CreateContext();
        var tokens = new List<string>();
        for (var i = 0; i < users.Length; i++)
        {
            var user = await db.Users.SingleAsync(u => u.Id == users[i].Id);
            tokens.Add(ApnsTestData.AddDevice(db, ApnsTestData.AddDeviceKey(db, user), seed: 100 + i).Token);
        }

        await db.SaveChangesAsync();
        return tokens;
    }

    private static async Task<Guid> SeedBoulderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = h.WallId, Name = "Crimpy", CreatedByUserId = h.Owner.Id };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }

    internal static async Task<List<ApnsSendJob>> DrainAsync(ApnsSendQueue queue)
    {
        var jobs = new List<ApnsSendJob>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        try
        {
            await foreach (var job in queue.ReadAllAsync(timeout.Token))
            {
                jobs.Add(job);
            }
        }
        catch (OperationCanceledException)
        {
            // Drained.
        }

        return jobs;
    }
}
