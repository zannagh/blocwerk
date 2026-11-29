// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Guests;

/// <summary>Leaving is no way out of the guest role, and the exemptions stay the guest's own.</summary>
public sealed class GuestRejoinTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGuestWhoLeavesOrIsRemoved_RejoinsAsAGuest(bool leaves)
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        var membership = WallMembershipServiceTests.Service(h);
        if (leaves)
        {
            h.ActingUser = s.Guest;
            await membership.LeaveAsync(h.WallId, deleteBetaVideos: true);
        }
        else
        {
            await membership.RemoveMemberAsync(h.WallId, s.Guest.Id);
        }

        h.ActingUser = h.Owner;
        var invite = await h.WallService.GetOrCreateJoinTokenAsync(h.WallId);
        h.ActingUser = s.Guest;
        await h.WallService.JoinWallAsync(invite);

        Assert.Equal(WallRole.Guest, await RoleAsync(h, s.Guest));
        await using var db = h.CreateContext();
        Assert.False(await db.WallFormerGuests.AnyAsync());
    }

    [Fact]
    public async Task OnceAnAdminLiftsTheRole_LeavingAndRejoiningMakesAMember()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        await h.WallService.SetMemberRoleAsync(h.WallId, s.Guest.Id, WallRole.Member);
        h.ActingUser = s.Guest;
        await WallMembershipServiceTests.Service(h).LeaveAsync(h.WallId, deleteBetaVideos: true);
        h.ActingUser = h.Owner;
        var invite = await h.WallService.GetOrCreateJoinTokenAsync(h.WallId);
        h.ActingUser = s.Guest;

        await h.WallService.JoinWallAsync(invite);

        Assert.Equal(WallRole.Member, await RoleAsync(h, s.Guest));
    }

    [Fact]
    public async Task TheRejoinedGuestsJoinEntry_Saves_AndNothingElseOfTheirsDoes()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        await using var db = h.CreateContext();
        db.CurrentUserId = s.Guest.Id;
        db.ActivityLog.Add(new ActivityLogEntry { WallId = h.WallId, UserId = s.Guest.Id, Type = ActivityType.MemberJoined });
        await db.SaveChangesAsync();

        db.ActivityLog.Add(new ActivityLogEntry { WallId = h.WallId, UserId = s.Guest.Id, Type = ActivityType.AttemptLogged });

        await Assert.ThrowsAsync<GuestReadOnlyException>(() => db.SaveChangesAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheThreeDViewLinkExemption_IsOnlyForTheirOwnLink(bool own)
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        await using var db = h.CreateContext();
        db.CurrentUserId = s.Guest.Id;
        db.WallVisitLinks.Add(new WallVisitLink
        {
            WallId = h.WallId, CreatedByUserId = own ? s.Guest.Id : h.Owner.Id, TokenHash = "t", Scope = WallVisitScope.View3D,
        });

        var refusal = await Record.ExceptionAsync(() => db.SaveChangesAsync());

        Assert.Equal(own ? null : typeof(GuestReadOnlyException), refusal?.GetType());
    }

    private static async Task<WallRole> RoleAsync(WallTestHarness h, User user)
    {
        await using var db = h.CreateContext();
        return (await db.WallMembers.SingleAsync(m => m.WallId == h.WallId && m.UserId == user.Id)).Role;
    }
}
