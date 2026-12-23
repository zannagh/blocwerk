// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Administration;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>An app admin finds a gym and an account and hands the one to the other.</summary>
public sealed class GymHandOverTests
{
    [Fact]
    public async Task OnlyAnAppAdmin_FindsGymsAndAccounts_AndNeverFromATablet()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);
        var tablet = Substitute.For<IKioskContext>();
        tablet.IsKiosk.Returns(true);
        foreach (var who in new[] { owner, await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "gone", appAdmin: true, suspended: true) })
        {
            var service = GymKit.HandOversAs(h, who);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GymsAsync("Block"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.PeopleAsync("sam"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.HandOverAsync(gymId, who.Id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.HandOverAsync(gymId, who.Id, alone: true));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.LogAsync(gymId));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SetHiddenAsync(gymId, true));
        }

        var root = await GymKit.AccountAsync(h, "root", appAdmin: true);
        await Assert.ThrowsAsync<KioskRestrictedException>(() => GymKit.HandOversAs(h, root, kiosk: tablet).GymsAsync("Block"));
        Assert.Equal([gymId], (await GymKit.HandOversAs(h, root).GymsAsync("bLOCK")).Select(g => g.Id));
    }

    [Fact]
    public async Task AnAccount_IsFoundByItsWholeConfirmedAddressOrLoginName_AndOnlyWhileItCanRunAGym()
    {
        using var h = new WallTestHarness();
        var root = GymKit.HandOversAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true));
        var ben = await AccountAsync(h, "ben", u => (u.Email, u.EmailVerified, u.LoginUsername) = ("ben@gym.example", true, "BenG"));
        await AccountAsync(h, "eve", u => u.Email = "eve@gym.example");
        await AccountAsync(h, "out", u => (u.Email, u.EmailVerified, u.SuspendedAt) = ("out@gym.example", true, DateTimeOffset.UtcNow));
        await AccountAsync(h, "left", u => (u.LoginUsername, u.DeletedAt) = ("left", DateTimeOffset.UtcNow));

        Assert.Equal([ben], (await root.PeopleAsync(" Ben@Gym.example ")).Select(p => p.Id));
        Assert.Equal([ben], (await root.PeopleAsync("beng")).Select(p => p.Id));
        foreach (var other in new[] { "ben", "gym.example", "eve@gym.example", "out@gym.example", "left", " ", null })
        {
            Assert.Empty(await root.PeopleAsync(other));
        }
    }

    [Fact]
    public async Task HandingOver_FromThePage_MakesThePersonTheMaintainer_AndShowsAHiddenGymAgain()
    {
        using var h = new WallTestHarness();
        var admin = await GymKit.AccountAsync(h, "root", appAdmin: true);
        var ben = await AccountAsync(h, "ben", u => u.LoginUsername = "ben");
        var (gymId, _) = await GymKit.GymAsync(h);
        await GymKit.HideAsync(h, gymId);

        var kit = await GymPageKit.RenderAsync<GymRequests>(h, admin, "administration/gym-requests");
        Assert.Contains("Hand a gym over", kit.Html, StringComparison.Ordinal);
        var panel = kit.The<GymHandOver>();
        panel.GymName = "Block";
        await panel.FindGymsAsync();
        await panel.PickAsync(Assert.Single(panel.Found!));
        panel.Account = "ben";
        await panel.FindPeopleAsync();
        await panel.HandOverAsync(panel.Picked!, Assert.Single(panel.People!));

        Assert.Equal("ben runs Blockhaus now. It is still hidden.", panel.Done);
        Assert.Equal(("ben", true), panel.Found!.Select(g => (g.Maintainer, g.IsHidden)).Single());
        Assert.Contains((ben, GymRole.Admin), await GymKit.RolesAsync(h, gymId));
        await panel.SetHiddenAsync(panel.Found![0]);
        Assert.False(panel.Found![0].IsHidden);

        await panel.HandOverAsync(panel.Found[0], new(Guid.NewGuid(), "nobody", DateTimeOffset.UtcNow));
        Assert.Equal("The gym or the account is no longer there. Search again.", panel.Error);

        // The admin loses the role while the page is open.
        await using (var db = h.CreateContext())
        {
            (await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == admin.Id)).Role = IdentityRole.User;
            await db.SaveChangesAsync();
        }

        await panel.PickAsync(panel.Found![0]);
        Assert.Equal("Only the app's admins can hand a gym over.", panel.Error);
        Assert.Null(panel.Found);
        Assert.Null(panel.Picked);
        Assert.Null(panel.People);
    }

    [Fact]
    public async Task ThePersonIsTold_AndOnlyWhenItWorked()
    {
        using var h = new WallTestHarness();
        var push = Substitute.For<IPushNotificationService>();
        var service = GymKit.HandOversAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true), push);
        var (gymId, _) = await GymKit.GymAsync(h);
        var ben = await GymKit.AccountAsync(h, "ben");

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.HandOverAsync(gymId, Guid.NewGuid()));
        await push.DidNotReceiveWithAnyArgs().NotifyGymHandedOverAsync(default, default);
        await service.HandOverAsync(gymId, ben.Id);
        await service.HandOverAsync(gymId, ben.Id);
        await push.Received(1).NotifyGymHandedOverAsync(ben.Id, gymId);
    }

    private static async Task<Guid> AccountAsync(WallTestHarness h, string name, Action<User> set)
    {
        var user = await GymKit.AccountAsync(h, name);
        await using var db = h.CreateContext();
        set(await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == user.Id));
        await db.SaveChangesAsync();
        return user.Id;
    }
}
