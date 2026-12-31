// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Any account adds gyms itself, up to a few; app admins without a limit.</summary>
public sealed class GymLimitTests
{
    [Fact]
    public async Task AnAccount_AddsThreeGyms_AndIsRefusedTheFourth()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");

        for (var i = 0; i < 3; i++)
        {
            Assert.True(await GymKit.ServiceAs(h, sam).MayAddAsync());
            var gym = await GymKit.ServiceAs(h, sam).CreateAsync(GymKit.Draft with { Name = $"Gym {i}" });
            Assert.True(gym.IsOwner);
        }

        Assert.False(await GymKit.ServiceAs(h, sam).MayAddAsync());
        await Assert.ThrowsAsync<GymLimitException>(() => GymKit.ServiceAs(h, sam).CreateAsync(GymKit.Draft with { Name = "Fourth" }));
        await using var db = h.CreateContext();
        Assert.Equal(3, await db.Gyms.CountAsync());
    }

    [Fact]
    public async Task AnAppAdmin_HasNoLimit()
    {
        using var h = new WallTestHarness();
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        for (var i = 0; i < 4; i++)
        {
            await GymKit.ServiceAs(h, admin).CreateAsync(GymKit.Draft with { Name = $"Gym {i}" });
        }

        Assert.True(await GymKit.ServiceAs(h, admin).MayAddAsync());
    }

    [Fact]
    public async Task ALimitOfNone_LeavesAddingToAppAdmins()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var service = GymKit.ServiceAs(h, sam, limits: new GymCreationOptions { MaxPerUser = 0 });

        Assert.False(await service.MayAddAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateAsync(GymKit.Draft));
    }

    [Fact]
    public async Task ATwin_IsSaidFirst_AndAddedOnlyWhenTheyGoOn()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        await GymKit.ServiceAs(h, sam).CreateAsync(GymKit.Draft);
        var twin = GymKit.Draft with { Name = "blockhaus", Address = "Anderswo 9, freiburg" };

        var refused = await Assert.ThrowsAsync<GymTwinException>(() => GymKit.ServiceAs(h, kim).CreateAsync(twin));
        Assert.Equal(GymService.TwinMessage, refused.Message);
        await GymKit.ServiceAs(h, kim).CreateAsync(twin with { AddAnyway = true });
        await GymKit.ServiceAs(h, kim).CreateAsync(twin with { Address = "Hafenstr. 2, Kiel" });
    }

    [Theory]
    [InlineData("Blockhaus Nord", "Neue Str. 5, 79098 Freiburg", true)]
    [InlineData("Block", "79100 Freiburg", true)]
    [InlineData("Blo", "Freiburg", false)]
    [InlineData("Blockhaus", "Hafenstr. 2, Kiel", false)]
    public async Task ATwin_IsFoundEitherWayRound_WhateverThePostcode(string name, string address, bool twin)
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        await GymKit.ServiceAs(h, sam).CreateAsync(GymKit.Draft with { Address = "Musterstr. 1, 79104 Freiburg" });

        var refused = await Record.ExceptionAsync(() => GymKit.ServiceAs(h, kim).CreateAsync(GymKit.Draft with { Name = name, Address = address }));

        Assert.Equal(twin, refused is GymTwinException);
    }

    [Fact]
    public async Task AnAppAdmin_WhoSaysNothing_AddsATwin()
    {
        using var h = new WallTestHarness();
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        await GymKit.ServiceAs(h, admin).CreateAsync(GymKit.Draft);

        await GymKit.ServiceAs(h, admin).CreateAsync(GymKit.Draft);
        await Assert.ThrowsAsync<GymTwinException>(() => GymKit.ServiceAs(h, admin).CreateAsync(GymKit.Draft with { AddAnyway = false }));
    }

    [Fact]
    public async Task OnlyAnAppAdmin_LinksAGymToTopLogger()
    {
        using var h = new WallTestHarness();
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var external = new ExternalGym { Name = "Blockhaus", ExternalId = "1", Source = ExternalSource.TopLogger };
        await using (var db = h.CreateContext())
        {
            db.ExternalGyms.Add(external);
            await db.SaveChangesAsync();
        }

        var linked = GymKit.Draft with { ExternalGymId = external.Id };
        var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymKit.ServiceAs(h, sam).CreateAsync(linked));
        Assert.Equal(GymService.ExternalGymMessage, refused.Message);
        var gym = await GymKit.ServiceAs(h, sam).CreateAsync(GymKit.Draft);
        await Assert.ThrowsAsync<UserFacingException>(() => GymKit.ServiceAs(h, sam).UpdateAsync(gym.Id, linked));

        Assert.Equal(external.Id, (await GymKit.ServiceAs(h, admin).UpdateAsync(gym.Id, linked)).ExternalGymId);
        Assert.Equal(external.Id, (await GymKit.ServiceAs(h, sam).UpdateAsync(gym.Id, linked)).ExternalGymId);
        Assert.Equal(external.Id, (await GymKit.ServiceAs(h, sam).UpdateAsync(gym.Id, GymKit.Draft)).ExternalGymId);
    }

    [Fact]
    public async Task ANewGym_IsToldToTheOtherAppAdmins()
    {
        using var h = new WallTestHarness();
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var push = Substitute.For<IPushNotificationService>();

        var gym = await GymKit.ServiceAs(h, sam, push: push).CreateAsync(GymKit.Draft);

        await push.Received(1).NotifyGymAddedAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { admin.Id })), gym.Id);
    }
}
