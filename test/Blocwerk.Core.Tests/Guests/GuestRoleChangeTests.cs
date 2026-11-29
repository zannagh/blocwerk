// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Guests;

/// <summary>Who may make a member a guest and back, and what goes with the demotion.</summary>
public sealed class GuestRoleChangeTests
{
    [Fact]
    public async Task AnAdmin_SetsAndLiftsGuest_WithTheUsualActivityEntry()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var admin = await h.AddMemberAsync("admin@test", WallRole.Admin);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        h.ActingUser = admin;

        await h.WallService.SetMemberRoleAsync(h.WallId, member.Id, WallRole.Guest);
        Assert.Equal(WallRole.Guest, await RoleAsync(h, member));
        await h.WallService.SetMemberRoleAsync(h.WallId, member.Id, WallRole.Member);
        Assert.Equal(WallRole.Member, await RoleAsync(h, member));

        await h.ActivityLog.Received(1).LogAsync(h.WallId, null, ActivityType.MemberRoleChanged, "Role changed to Guest");
    }

    [Fact]
    public async Task NobodyDemotesTheOwner_NoAdminDemotesThemselves_AndOnlyAdminsChangeRoles()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var admin = await h.AddMemberAsync("admin@test", WallRole.Admin);
        var moderator = await h.AddMemberAsync("mod@test", WallRole.Moderator);
        var guest = await h.AddMemberAsync("guest@test", WallRole.Guest);

        h.ActingUser = admin;
        Assert.Equal(WallService.OwnerRoleMessage, (await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.WallService.SetMemberRoleAsync(h.WallId, h.Owner.Id, WallRole.Guest))).Message);
        Assert.Equal(WallService.SelfRoleMessage, (await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.WallService.SetMemberRoleAsync(h.WallId, admin.Id, WallRole.Guest))).Message);

        h.ActingUser = moderator;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.WallService.SetMemberRoleAsync(h.WallId, guest.Id, WallRole.Member));
        h.ActingUser = guest;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.WallService.SetMemberRoleAsync(h.WallId, guest.Id, WallRole.Admin));
        Assert.Equal(WallRole.Admin, await RoleAsync(h, admin));
        Assert.Equal(WallRole.Guest, await RoleAsync(h, guest));
    }

    [Fact]
    public async Task MakingAGuest_TakesThemOffTheTablet_EndsTheirSession_AndReplacesTheInvite()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var invite = await h.WallService.GetOrCreateJoinTokenAsync(h.WallId);
        await using (var db = h.CreateContext())
        {
            var row = await db.WallMembers.SingleAsync(m => m.UserId == member.Id);
            row.KioskConsentedAt = DateTimeOffset.UtcNow;
            row.KioskPinLength = 4;
            db.ClimbingSessions.Add(new ClimbingSession { UserId = member.Id, WallId = h.WallId });
            await db.SaveChangesAsync();
        }

        await h.WallService.SetMemberRoleAsync(h.WallId, member.Id, WallRole.Guest);

        await using var after = h.CreateContext();
        var demoted = await after.WallMembers.SingleAsync(m => m.UserId == member.Id);
        Assert.Null(demoted.KioskConsentedAt);
        Assert.Equal(0, demoted.KioskPinLength);
        Assert.NotNull((await after.ClimbingSessions.SingleAsync(s => s.UserId == member.Id)).EndedAt);
        Assert.NotEqual(invite, (await after.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId)).JoinToken);
    }

    private static async Task<WallRole> RoleAsync(WallTestHarness h, User user)
    {
        await using var db = h.CreateContext();
        return (await db.WallMembers.SingleAsync(m => m.WallId == h.WallId && m.UserId == user.Id)).Role;
    }
}
