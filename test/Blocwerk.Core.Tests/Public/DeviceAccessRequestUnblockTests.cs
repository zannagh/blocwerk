// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using static Blocwerk.Core.Tests.Public.AccessRequestKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>The app's two routes for blocked accounts: who gets which status, and that a second unblock is no error.</summary>
public sealed class DeviceAccessRequestUnblockTests
{
    [Fact]
    public async Task AnAdmin_ReadsWhoIsBlocked_AndUnblocks_AlsoTwice()
    {
        using var h = await WallAsync();
        var admin = await h.AddMemberAsync("admin@test", WallRole.Admin);
        await BlockedAsync(h, "sam");
        var api = new DeviceAccessRequestsController(ServiceAs(h, admin));

        var item = Assert.Single(Items(await api.Blocked(h.WallId, default)));
        Assert.Equal(200, Status(await api.Unblock(h.WallId, item.Id, default)));
        Assert.Empty(Items(await api.Blocked(h.WallId, default)));
        Assert.Equal(200, Status(await api.Unblock(h.WallId, item.Id, default)));
    }

    [Fact]
    public async Task AMember_Gets403_AndTheBlockedAccountItself404()
    {
        using var h = await WallAsync();
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var sam = await BlockedAsync(h, "sam");
        var id = Assert.Single(await RowsAsync(h)).Id;

        foreach (var (who, status) in new (User, int)[] { (member, 403), (sam, 404) })
        {
            var api = new DeviceAccessRequestsController(ServiceAs(h, who));
            Assert.Equal(status, Status(await api.Blocked(h.WallId, default)));
            Assert.Equal(status, Status(await api.Unblock(h.WallId, id, default)));
        }

        Assert.Equal(AccessRequestStatus.Blocked, Assert.Single(await RowsAsync(h)).Status);
    }

    private static IReadOnlyList<BlockedRequesterItem> Items(IActionResult answer) =>
        Assert.IsAssignableFrom<IReadOnlyList<BlockedRequesterItem>>(Assert.IsType<ObjectResult>(answer).Value);

    private static int? Status(IActionResult answer) =>
        answer is ObjectResult body ? body.StatusCode : Assert.IsType<StatusCodeResult>(answer).StatusCode;
}
