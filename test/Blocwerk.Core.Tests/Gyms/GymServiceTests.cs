// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Gyms for each kind of caller: who adds, reads, changes and maintains one, and who is refused.</summary>
public sealed class GymServiceTests
{
    [Fact]
    public async Task AnAppAdmin_AddsAGym_AndBecomesItsOwnerAndAdmin()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam", appAdmin: true);

        var gym = await GymKit.ServiceAs(h, sam).CreateAsync(GymKit.Draft with { Name = "  Blockhaus ", Latitude = 47.99, Longitude = 7.85 });

        Assert.Equal(("Blockhaus", "Gym", true, GymRole.Admin, false), (gym.Name, gym.Kind.ToString(), gym.IsOwner, gym.MyRole, gym.IsHidden));
        Assert.Equal([(sam.Id, GymRole.Admin)], await GymKit.RolesAsync(h, gym.Id));
    }

    [Fact]
    public async Task WithNoGymsForAccounts_OnlyAnAppAdmin_AddsAGym()
    {
        using var h = new WallTestHarness();
        var (_, gymAdmin) = await GymKit.GymAsync(h);
        var refused = new[] { gymAdmin, await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "suspended", appAdmin: true, suspended: true) };
        foreach (var who in refused)
        {
            Assert.False(await GymKit.ServiceAs(h, who, limits: new GymCreationOptions { MaxPerUser = 0 }).MayAddAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who, limits: new GymCreationOptions { MaxPerUser = 0 }).CreateAsync(GymKit.Draft));
        }

        Assert.False(await GymKit.ServiceAs(h, null).MayAddAsync());
        Assert.True(await GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "admin", appAdmin: true)).MayAddAsync());
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.Gyms.CountAsync());
    }

    [Fact]
    public async Task SignedOut_Suspended_AndNotAgreedCallers_AddNothing_AndReadNothing()
    {
        using var h = new WallTestHarness();
        var (gymId, _) = await GymKit.GymAsync(h);
        var suspended = await GymKit.AccountAsync(h, "suspended", suspended: true);
        var fresh = await GymKit.AccountAsync(h, "fresh", appAdmin: true);
        fresh.TermsAcceptedAt = null;

        // Nobody signed in and a suspended account read only what is public, so nothing while the public walls are
        // switched off (GymSignedOutTests and GymReachAndRoleFixTests have the switched-on side).
        foreach (var (who, publicWalls) in new[] { ((User?)null, PublicWallsSwitch.Off), (suspended, PublicWallsSwitch.Off) })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who, publicWalls).CreateAsync(GymKit.Draft));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who, publicWalls).GetAsync(gymId));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who, publicWalls).ListAsync(0, 20));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who, publicWalls).SearchAsync("Block", null));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who, publicWalls).WallsAsync(gymId));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who, publicWalls).RemoveMemberAsync(gymId, Guid.NewGuid()));
        }

        await Assert.ThrowsAsync<TermsNotAcceptedException>(() => GymKit.ServiceAs(h, fresh).CreateAsync(GymKit.Draft));
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.Gyms.CountAsync());
    }

    [Theory]
    [InlineData(null, "Musterstr. 1", GymKind.Gym, null, null, GymService.NameAndAddressMessage)]
    [InlineData("Blockhaus", " ", GymKind.Gym, null, null, GymService.NameAndAddressMessage)]
    [InlineData("Fels", "Schwarzwald", GymKind.Crag, null, null, GymService.CragMessage)]
    [InlineData("Blockhaus", "Freiburg", GymKind.Gym, 47.9, null, GymService.CoordinatesMessage)]
    [InlineData("Blockhaus", "Freiburg", GymKind.Gym, 91.0, 7.8, GymService.CoordinatesMessage)]
    public async Task ABadDraft_IsRefused_WithItsReason(string? name, string address, GymKind kind, double? latitude, double? longitude, string message)
    {
        using var h = new WallTestHarness();
        var service = GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "sam", appAdmin: true));

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => service.CreateAsync(new GymDraft(name, kind, address, latitude, longitude, null)));

        Assert.Equal(message, refused.Message);
    }

    [Fact]
    public async Task AnAppAdmin_AddsManyGymsADay_AndAnUnknownTopLoggerGymIsRefused()
    {
        using var h = new WallTestHarness();
        var service = GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "sam", appAdmin: true));
        await Assert.ThrowsAsync<UserFacingException>(() => service.CreateAsync(GymKit.Draft with { ExternalGymId = Guid.NewGuid() }));
        for (var i = 0; i < 5; i++)
        {
            await service.CreateAsync(GymKit.Draft with { Name = "Gym " + i });
        }

        Assert.Equal(5, (await service.MineAsync()).Count);
    }

    [Fact]
    public async Task TheList_Pages_TheSearchFindsNameAndTown_AndAHiddenGymIsInNeither()
    {
        using var h = new WallTestHarness();
        var stranger = await GymKit.AccountAsync(h, "stranger");
        var (blockhaus, _) = await GymKit.GymAsync(h, "Blockhaus");
        await GymKit.GymAsync(h, "Boulderwelt");
        var (hidden, hiddenOwner) = await GymKit.GymAsync(h, "Blockwerk Hidden");
        await GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true)).SetHiddenAsync(hidden, true);
        var service = GymKit.ServiceAs(h, stranger);

        var first = await service.ListAsync(0, 1);
        var second = await service.ListAsync(first.NextPage!.Value, 1);

        Assert.Equal(["Blockhaus"], first.Gyms.Select(g => g.Name));
        Assert.Equal(["Boulderwelt"], second.Gyms.Select(g => g.Name));
        Assert.Null(second.NextPage);
        Assert.Equal([blockhaus], (await service.SearchAsync("bLOCK", "freiburg")).Select(g => g.Id));
        Assert.Empty(await service.SearchAsync("Block", "Berlin"));
        Assert.Empty(await service.SearchAsync("B", null));
        Assert.Null(await service.GetAsync(hidden));
        Assert.True((await GymKit.ServiceAs(h, hiddenOwner).GetAsync(hidden))!.IsHidden);
        Assert.Equal((false, null), ((await service.GetAsync(blockhaus))!.IsOwner, (await service.GetAsync(blockhaus))!.MyRole));
    }

    [Fact]
    public async Task OnlyAdmins_ChangeAGym_AModeratorAndAStrangerAreRefused()
    {
        using var h = new WallTestHarness();
        var (admin, moderator, stranger) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin), (moderator, GymRole.Moderator));
        var changed = GymKit.Draft with { Name = "Blockhaus Freiburg" };

        Assert.Equal("Blockhaus Freiburg", (await GymKit.ServiceAs(h, admin).UpdateAsync(gymId, changed)).Name);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, moderator).UpdateAsync(gymId, changed));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, stranger).UpdateAsync(gymId, changed));
        await Assert.ThrowsAsync<UserFacingException>(() => GymKit.ServiceAs(h, admin).UpdateAsync(gymId, changed with { Kind = GymKind.Crag }));
        Assert.Equal(GymService.NotFoundMessage, (await Assert.ThrowsAsync<InvalidOperationException>(() => GymKit.ServiceAs(h, admin).UpdateAsync(Guid.NewGuid(), changed))).Message);
    }

    [Fact]
    public async Task Admins_NameAndRemoveMaintainers_TheOwnerStays_AndAModeratorOnlyLeaves()
    {
        using var h = new WallTestHarness();
        var (moderator, newcomer, stranger) = (await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "new"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        var asOwner = GymKit.ServiceAs(h, owner);

        await GymKit.JoinAsync(h, owner, gymId, newcomer, GymRole.Moderator);
        await asOwner.SetMemberAsync(gymId, newcomer.Id, GymRole.Admin);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, moderator).SetMemberAsync(gymId, stranger.Id, GymRole.Moderator));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, moderator).RemoveMemberAsync(gymId, newcomer.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, stranger).MembersAsync(gymId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, stranger).RemoveMemberAsync(gymId, stranger.Id));
        Assert.Equal(GymService.OwnerMessage, (await Assert.ThrowsAsync<UserFacingException>(() => GymKit.ServiceAs(h, newcomer).RemoveMemberAsync(gymId, owner.Id))).Message);
        Assert.Equal(GymService.OwnerMessage, (await Assert.ThrowsAsync<UserFacingException>(() => GymKit.ServiceAs(h, newcomer).SetMemberAsync(gymId, owner.Id, GymRole.Moderator))).Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => asOwner.SetMemberAsync(gymId, Guid.NewGuid(), GymRole.Admin));

        var listed = await GymKit.ServiceAs(h, moderator).MembersAsync(gymId);
        Assert.Equal([(owner.Id, GymRole.Admin, true), (moderator.Id, GymRole.Moderator, false), (newcomer.Id, GymRole.Admin, false)], listed.Select(m => (m.UserId, m.Role, m.IsOwner)));

        await GymKit.ServiceAs(h, moderator).RemoveMemberAsync(gymId, moderator.Id);
        await asOwner.RemoveMemberAsync(gymId, newcomer.Id);
        Assert.Equal([(owner.Id, GymRole.Admin)], await GymKit.RolesAsync(h, gymId));
    }

    [Fact]
    public async Task TheGymsWalls_AreAllThere_ForAMaintainer_AndForAStrangerOnlyWhilePublicWallsAreOn()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var stranger = await GymKit.AccountAsync(h, "stranger");
        var (gymId, owner) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);

        Assert.Equal([h.WallId], (await GymKit.ServiceAs(h, owner, PublicWallsSwitch.Off).WallsAsync(gymId)).Select(x => x.Id));
        Assert.Equal([h.WallId], (await GymKit.ServiceAs(h, stranger).WallsAsync(gymId)).Select(x => x.Id));
        Assert.Empty(await GymKit.ServiceAs(h, stranger, PublicWallsSwitch.Off).WallsAsync(gymId));
        Assert.Equal([h.WallId], (await GymKit.ServiceAs(h, h.Owner, PublicWallsSwitch.Off).WallsAsync(gymId)).Select(x => x.Id));
    }
}
