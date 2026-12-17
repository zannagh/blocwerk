// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Apns;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Apns;

/// <summary>A wall update ready to review reaches the phones of the wall's owner and admins, and honours its opt-out.</summary>
public sealed class ApnsWallUpdateReadyTests
{
    [Fact]
    public async Task GoesToTheOwnerAndEveryAdmin_NotToPlainMembers_WithTheReviewPage()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var admin = await h.AddMemberAsync("admin@test", WallRole.Admin);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var tokens = await ApnsFanOutTests.GiveTokensAsync(h, h.Owner, admin, member);
        var queue = new ApnsSendQueue();

        await ApnsFanOutTests.Service(h, queue).NotifyWallUpdateReadyAsync(h.WallId);

        var jobs = await ApnsFanOutTests.DrainAsync(queue);
        Assert.Equal(new[] { tokens[0], tokens[1] }.Order(), jobs.Select(j => j.Token).Order());
        using var payload = JsonDocument.Parse(jobs[0].PayloadJson);
        Assert.Equal($"/walls/{h.WallId}/update", payload.RootElement.GetProperty("url").GetString());
        Assert.Equal($"wall-update-{h.WallId}", jobs[0].CollapseId);
    }

    [Fact]
    public async Task AnAdminWhoOptedOut_GetsNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await ApnsFanOutTests.GiveTokensAsync(h, h.Owner);
        await using (var db = h.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Id == h.Owner.Id)).DisabledNotifications = NotificationType.WallUpdateReady;
            await db.SaveChangesAsync();
        }

        var queue = new ApnsSendQueue();
        await ApnsFanOutTests.Service(h, queue).NotifyWallUpdateReadyAsync(h.WallId);

        Assert.Empty(await ApnsFanOutTests.DrainAsync(queue));
    }

    [Fact]
    public async Task OnAWallWithNothingLiveYet_SaysTheWallIsReady_WithItsOwnTag()
    {
        using var h = new WallTestHarness();
        await SeedScanFirstWallAsync(h);

        var (body, tag) = await SendAsync(h);

        Assert.Contains("is ready. Check the holds we found", body);
        Assert.Equal($"wall-ready-{h.WallId}", tag);
    }

    [Fact]
    public async Task OnAGenerationZeroWall_WithHolds_UsesTheNormalWording()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 2);
        await RemoveWallPhotoAsync(h);

        var (body, tag) = await SendAsync(h);

        Assert.Contains("is ready to review", body);
        Assert.Equal($"wall-update-{h.WallId}", tag);
    }

    [Fact]
    public async Task OnAGenerationZeroWall_WithBoulders_UsesTheNormalWording()
    {
        using var h = new WallTestHarness();
        await SeedScanFirstWallAsync(h);
        await using (var db = h.CreateContext())
        {
            db.Boulders.Add(new Boulder { WallId = h.WallId, Name = "B", CreatedByUserId = h.Owner.Id });
            await db.SaveChangesAsync();
        }

        var (body, tag) = await SendAsync(h);

        Assert.Contains("is ready to review", body);
        Assert.Equal($"wall-update-{h.WallId}", tag);
    }

    [Fact]
    public async Task AnAdminWhoOptedOut_GetsNoFirstSetupNoticeEither()
    {
        using var h = new WallTestHarness();
        await SeedScanFirstWallAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Id == h.Owner.Id)).DisabledNotifications = NotificationType.WallUpdateReady;
            await db.SaveChangesAsync();
        }

        var queue = new ApnsSendQueue();
        await ApnsFanOutTests.Service(h, queue).NotifyWallUpdateReadyAsync(h.WallId);

        Assert.Empty(await ApnsFanOutTests.DrainAsync(queue));
    }

    private static async Task SeedScanFirstWallAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        await RemoveWallPhotoAsync(h);
    }

    private static async Task RemoveWallPhotoAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(x => x.SetProperty(w => w.Photo, (byte[]?)null));
    }

    private static async Task<(string Body, string? Tag)> SendAsync(WallTestHarness h)
    {
        await ApnsFanOutTests.GiveTokensAsync(h, h.Owner);
        var queue = new ApnsSendQueue();
        await ApnsFanOutTests.Service(h, queue).NotifyWallUpdateReadyAsync(h.WallId);
        var job = Assert.Single(await ApnsFanOutTests.DrainAsync(queue));
        using var payload = JsonDocument.Parse(job.PayloadJson);
        return (payload.RootElement.ToString(), job.CollapseId);
    }
}
