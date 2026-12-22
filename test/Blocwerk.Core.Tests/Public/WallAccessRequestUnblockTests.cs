// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Web.Components.Pages.Walls;
using static Blocwerk.Core.Tests.Public.AccessRequestKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Who may not ask a wall again after "Decline and block", as its admins see it, and taking the block back.</summary>
public sealed class WallAccessRequestUnblockTests
{
    [Fact]
    public async Task AnUnblockedAccount_MayAskAgainAtOnce_AndTheRowSaysWhoUnblockedIt()
    {
        using var h = await WallAsync();
        var admin = await h.AddMemberAsync("admin@test", WallRole.Admin);
        var sam = await BlockedAsync(h, "sam");
        Assert.Equal(AccessRequestPhase.NotAccepted, (await ServiceAs(h, sam).RequestAsync(h.WallId, null, null)).Phase);
        var item = Assert.Single(await ServiceAs(h, admin).BlockedAsync(h.WallId));

        await ServiceAs(h, admin).UnblockAsync(h.WallId, item.Id);

        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal((AccessRequestStatus.Unblocked, admin.Id), (row.Status, row.DecidedByUserId));
        Assert.Empty(await ServiceAs(h, admin).BlockedAsync(h.WallId));
        Assert.Equal(AccessRequestPhase.CanRequest, (await ServiceAs(h, sam).MyStateAsync(h.WallId)).Phase);
        Assert.Equal(AccessRequestPhase.Pending, (await ServiceAs(h, sam).RequestAsync(h.WallId, null, null)).Phase);
    }

    [Fact]
    public async Task AnAccountBlockedTwice_IsOneLine_AndOneUnblockFreesIt_OnThisWallOnly()
    {
        using var h = await WallAsync();
        var other = await PublicWallAsync(h);
        var sam = await BlockedAsync(h, "sam");
        var kim = await BlockedAsync(h, "kim");
        await using (var db = h.CreateContext())
        {
            // As when an account with an open request takes over a blocked one, and that request is then blocked too.
            db.WallAccessRequests.AddRange(new[] { h.WallId, other }.Select(wall => new WallAccessRequest
            {
                WallId = wall, UserId = sam.Id, Status = AccessRequestStatus.Blocked, CreatedAt = Start.AddDays(-9), DecidedAt = Start.AddDays(-8),
            }));
            await db.SaveChangesAsync();
        }

        var items = await ServiceAs(h, h.Owner).BlockedAsync(h.WallId);
        Assert.Equal(2, items.Count);
        var samsRows = (await RowsAsync(h)).Where(r => r.UserId == sam.Id && r.WallId == h.WallId).Select(r => r.Id).ToList();
        await ServiceAs(h, h.Owner).UnblockAsync(h.WallId, items.Single(i => samsRows.Contains(i.Id)).Id);

        Assert.Equal(AccessRequestPhase.CanRequest, (await ServiceAs(h, sam).MyStateAsync(h.WallId)).Phase);
        var left = (await RowsAsync(h)).Where(r => r.Status == AccessRequestStatus.Blocked).Select(r => (r.UserId, r.WallId));
        Assert.Equal(new[] { (kim.Id, h.WallId), (sam.Id, other) }.ToHashSet(), left.ToHashSet());
    }

    [Fact]
    public async Task OnlyTheWallsAdmins_SeeAndUnblock()
    {
        using var h = await WallAsync();
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var sam = await BlockedAsync(h, "sam");
        var id = Assert.Single(await RowsAsync(h)).Id;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, member).BlockedAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, member).UnblockAsync(h.WallId, id));
        await Assert.ThrowsAsync<AccessRequestsUnavailableException>(() => ServiceAs(h, sam).BlockedAsync(h.WallId));
        await Assert.ThrowsAsync<AccessRequestsUnavailableException>(() => ServiceAs(h, sam).UnblockAsync(h.WallId, id));

        Assert.Equal(AccessRequestStatus.Blocked, Assert.Single(await RowsAsync(h)).Status);
    }

    [Fact]
    public async Task AnUnblock_TouchesOnlyABlockOfThisWall()
    {
        using var h = await WallAsync();
        var other = await PublicWallAsync(h);
        await BlockedAsync(h, "sam");
        var kim = await StrangerAsync(h, "kim");
        await ServiceAs(h, kim).RequestAsync(h.WallId, null, null);
        var waiting = await PendingIdAsync(h, kim.Id);
        var blocked = (await RowsAsync(h)).Single(r => r.Status == AccessRequestStatus.Blocked).Id;

        await ServiceAs(h, h.Owner).UnblockAsync(other, blocked);
        await ServiceAs(h, h.Owner).UnblockAsync(h.WallId, waiting);

        var rows = await RowsAsync(h);
        Assert.Equal(AccessRequestStatus.Blocked, rows.Single(r => r.Id == blocked).Status);
        Assert.Equal(AccessRequestStatus.Pending, rows.Single(r => r.Id == waiting).Status);
        Assert.Empty(await ServiceAs(h, h.Owner).BlockedAsync(other));
    }

    [Fact]
    public async Task TheList_NamesOnlyWhoSharesTheirInfo_LastBlockedFirst_AndNeverTheEmailOrId()
    {
        using var h = await WallAsync();
        var clock = new MovableClock(Start);
        var silent = await BlockedAsync(h, "Realname", clock: clock);
        clock.Now = Start.AddDays(1);
        var open = await BlockedAsync(h, "Openo", sharesInfo: true, clock);

        var items = await ServiceAs(h, h.Owner, clock).BlockedAsync(h.WallId);

        Assert.Equal(["Openo", AccessRequestRules.PrivateName], items.Select(i => i.Name));
        Assert.Equal([Start.AddDays(1), Start], items.Select(i => i.BlockedAt!.Value));
        var json = JsonSerializer.Serialize(items);
        foreach (var text in new[] { "secret.example", "Realname", silent.Id.ToString(), open.Id.ToString() })
        {
            Assert.DoesNotContain(text, json);
        }
    }

    [Fact]
    public async Task TheCardsQueue_KeepsTheBlockedAccount_AndSaysWhenItIsUnblocked()
    {
        using var h = await WallAsync();
        await ServiceAs(h, await StrangerAsync(h, "sam")).RequestAsync(h.WallId, null, null);
        var queue = new AccessRequestQueue(ServiceAs(h, h.Owner));
        await queue.LoadAsync(h.WallId);

        await queue.DecideAsync(h.WallId, Assert.Single(queue.Pending), AccessRequestAction.DeclineAndBlock);
        var item = Assert.Single(queue.Blocked);
        Assert.True(queue.Visible);
        await queue.UnblockAsync(h.WallId, item);

        Assert.Empty(queue.Blocked);
        Assert.Equal(AccessRequestQueue.Unblocked, queue.Message);
        var fresh = new AccessRequestQueue(ServiceAs(h, h.Owner));
        await fresh.LoadAsync(h.WallId);
        Assert.False(fresh.Visible);
    }

    [Fact]
    public async Task ARequestThisAdminReported_StaysOffTheirList_WhenAnotherIsBlocked()
    {
        using var h = await WallAsync();
        var (sam, kim) = (await StrangerAsync(h, "sam"), await StrangerAsync(h, "kim"));
        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null);
        await ServiceAs(h, kim).RequestAsync(h.WallId, null, null);
        var reported = await PendingIdAsync(h, sam.Id);
        var queue = new AccessRequestQueue(ServiceAs(h, h.Owner));
        await queue.LoadAsync(h.WallId);

        queue.Hide(reported);
        await queue.DecideAsync(h.WallId, Assert.Single(queue.Pending), AccessRequestAction.DeclineAndBlock);

        Assert.Empty(queue.Pending);
        Assert.Single(queue.Blocked);
        Assert.Equal(reported, await PendingIdAsync(h, sam.Id));
    }

    private static async Task<WallTestHarness> WallAsync()
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        return h;
    }

    private static async Task<User> BlockedAsync(WallTestHarness h, string name, bool sharesInfo = false, MovableClock? clock = null)
    {
        var user = await StrangerAsync(h, name, sharesInfo);
        await ServiceAs(h, user, clock).RequestAsync(h.WallId, null, "Typed");
        await ServiceAs(h, h.Owner, clock).DecideAsync(h.WallId, await PendingIdAsync(h, user.Id), AccessRequestAction.DeclineAndBlock);
        return user;
    }
}
