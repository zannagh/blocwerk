// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Attention;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using static Blocwerk.Core.Tests.Public.AccessRequestKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>A wall's admins see the name and address of who asks, where the person was told; nobody else ever does.</summary>
public sealed class WhoAsksTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheAdmins_SeeNameAndAddress_OfSomebodyWhoWasTold_WhateverTheyShare(bool shares)
    {
        using var h = await WallAsync();
        var sam = await StrangerAsync(h, "sam", shares);
        await AskAsync(h, sam);

        var item = Assert.Single(await ServiceAs(h, h.Owner).PendingAsync(h.WallId));

        Assert.Equal(("sam", "sam@secret.example", false, false), (item.Name, item.Email, item.EmailConfirmed, item.NameIsTheirOwnChoice));
        Assert.Null(Assert.Single(await RowsAsync(h)).ShownName);
    }

    [Fact]
    public async Task TheCallersOwnState_SaysWhatTheAdminsWouldSee()
    {
        using var h = await WallAsync();
        var sam = await StrangerAsync(h, "sam");
        await using (var db = h.CreateContext())
        {
            var row = await db.Users.SingleAsync(u => u.Id == sam.Id);
            (row.CustomDisplayName, row.EmailVerified) = ("Sammy", true);
            await db.SaveChangesAsync();
        }

        var account = (await ServiceAs(h, sam).MyStateAsync(h.WallId)).Account!;

        Assert.Equal(("Sammy", "sam@secret.example", true), (account.Name, account.Email, account.EmailConfirmed));
    }

    [Fact]
    public async Task NobodyButTheWallsAdmins_ReadsTheQueue()
    {
        using var h = await WallAsync();
        await AskAsync(h, await StrangerAsync(h, "sam"));
        var member = await StrangerAsync(h, "member");
        var guest = await StrangerAsync(h, "guest");
        var other = await StrangerAsync(h, "other");
        var site = await StrangerAsync(h, "site");
        var otherWall = await PublicWallAsync(h);
        await using (var db = h.CreateContext())
        {
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = member.Id, Role = WallRole.Member });
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = guest.Id, Role = WallRole.Guest });
            db.WallMembers.Add(new WallMember { WallId = otherWall, UserId = other.Id, Role = WallRole.Admin });
            (await db.Users.SingleAsync(u => u.Id == site.Id)).Role = IdentityRole.Admin;
            await db.SaveChangesAsync();
        }

        site.Role = IdentityRole.Admin;
        foreach (var who in new[] { member, guest })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, who).PendingAsync(h.WallId));
        }

        foreach (var who in new[] { other, site })
        {
            await Assert.ThrowsAsync<AccessRequestsUnavailableException>(() => ServiceAs(h, who).PendingAsync(h.WallId));
        }
    }

    [Fact]
    public async Task ARequestWhosePersonWasNotTold_ReadsAsBefore()
    {
        using var h = await WallAsync();
        var typed = await StrangerAsync(h, "typed");
        var sharing = await StrangerAsync(h, "sharing", sharesInfo: true);
        await ServiceAs(h, typed).RequestAsync(h.WallId, null, "Famous");
        await ServiceAs(h, sharing).RequestAsync(h.WallId, null, null);

        var items = await ServiceAs(h, h.Owner).PendingAsync(h.WallId);

        Assert.Equal(["Famous", "sharing"], items.Select(i => i.Name).Order());
        Assert.All(items, i => Assert.Null(i.Email));
    }

    [Fact]
    public async Task AnOldAppsRequest_WithoutAName_IsRefused_AndNothingIsStored()
    {
        using var h = await WallAsync();
        var sam = await StrangerAsync(h, "sam");

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => ServiceAs(h, sam).RequestAsync(h.WallId, "hi", "  "));

        Assert.Equal("Please add your name, so that the wall's admins know who asks. Or ask on the website.", refused.Message);
        Assert.Empty(await RowsAsync(h));
    }

    [Theory]
    [InlineData("\u200B\u200B")]
    [InlineData(" \u2060\uFEFF \u200D ")]
    [InlineData("\u3164\u2800")]
    public async Task ATypedNameNobodyCanSee_IsNoName(string typed)
    {
        using var h = await WallAsync();
        var sam = await StrangerAsync(h, "sam");

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => ServiceAs(h, sam).RequestAsync(h.WallId, null, typed));

        Assert.Equal(WallAccessRequestService.NameNeeded, refused.Message);
        Assert.Empty(await RowsAsync(h));
    }

    [Fact]
    public async Task ThePushAndTheLog_CarryNeitherNameNorAddress()
    {
        using var h = await WallAsync();
        var sam = await StrangerAsync(h, "Quentin");
        var push = Substitute.For<IPushNotificationService>();
        var log = new CapturingLogger<WallAccessRequestService>();

        await ServiceAs(h, sam, push: push, logger: log).RequestAsync(h.WallId, null, null, showsAccount: true);
        await ServiceAs(h, h.Owner, logger: log).DecideAsync(h.WallId, await PendingIdAsync(h, sam.Id), AccessRequestAction.Decline);

        var said = string.Join('|', log.Lines.Select(l => l.Message))
                   + string.Join('|', push.ReceivedCalls().SelectMany(c => c.GetArguments()));
        Assert.NotEmpty(log.Lines);
        Assert.DoesNotContain("Quentin", said, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TheBlockedList_NamesSomebodyWhoWasTold_WithoutAnAddress_AndAMergeForgetsThat()
    {
        using var h = await WallAsync();
        var sam = await StrangerAsync(h, "sam");
        await AskAsync(h, sam);
        await ServiceAs(h, h.Owner).DecideAsync(h.WallId, await PendingIdAsync(h, sam.Id), AccessRequestAction.DeclineAndBlock);

        var blocked = Assert.Single(await ServiceAs(h, h.Owner).BlockedAsync(h.WallId));

        Assert.Equal("sam", blocked.Name);
        var taking = await StrangerAsync(h, "taking");
        await using (var db = h.CreateContext())
        {
            await AccessRequestMerge.MergeAsync(db, sam.Id, taking.Id);
            await db.SaveChangesAsync();
        }

        Assert.Equal(AccessRequestRules.PrivateName, Assert.Single(await ServiceAs(h, h.Owner).BlockedAsync(h.WallId)).Name);
    }

    [Fact]
    public async Task TheAttentionEntry_CarriesTheAddress_OnlyOfSomebodyWhoWasTold()
    {
        using var h = await WallAsync();
        await AskAsync(h, await StrangerAsync(h, "told"));
        await ServiceAs(h, await StrangerAsync(h, "old")).RequestAsync(h.WallId, null, "Typed");
        var items = await ServiceAs(h, h.Owner).PendingAsync(h.WallId);

        var entries = items.Select(i => DeviceAttentionEntry.From(AttentionService.Entry(i, h.WallId, "Wall"))).ToList();

        Assert.Equal(["told@secret.example", null], entries.Select(e => e.Email));
        Assert.All(entries, e => Assert.DoesNotContain("secret.example", $"{e.Title}{e.Detail}", StringComparison.Ordinal));
    }

    private static Task AskAsync(Core.Tests.WallTestHarness h, User who) =>
        ServiceAs(h, who).RequestAsync(h.WallId, null, "Ignored", showsAccount: true);
}
