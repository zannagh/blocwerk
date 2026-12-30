// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Tests.ApiAnswers;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Invitations to help run a gym on the companion app's routes.</summary>
public sealed class DeviceGymInvitationTests
{
    [Fact]
    public async Task AnAdminInvites_AndWhoOpensTheLink_AcceptsItOnce()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var (gymId, owner) = await GymKit.GymAsync(h);

        var link = Ok<DeviceGymInvitationLink>(await As(h, owner).Invite(gymId, new("moderator"), default));
        var body = new DeviceGymInvitationTokenRequest(link.Token);

        // The token stands behind the #, which a browser sends to nobody.
        Assert.Equal($"https://gym.test/gyms/invitation#{link.Token}", link.Url);
        var offer = Ok<DeviceGymInvitationOffer>(await As(h, sam).Open(body, default));
        Assert.Equal((gymId, "Blockhaus", "Moderator", false), (offer.GymId, offer.GymName, offer.Role, offer.AlreadyHeld));
        Assert.DoesNotContain(owner.Id.ToString(), JsonSerializer.Serialize(offer), StringComparison.OrdinalIgnoreCase);
        Assert.Single(await GymKit.RolesAsync(h, gymId));

        Assert.Equal(gymId, Ok<DeviceGymJoined>(await As(h, sam).Accept(body, default)).GymId);

        Assert.Contains((sam.Id, GymRole.Moderator), await GymKit.RolesAsync(h, gymId));
        Assert.Equal(404, Status(await As(h, kim).Open(body, default)));
        Assert.Equal(400, Status(await As(h, kim).Accept(body, default)));
        Assert.Equal(2, (await GymKit.RolesAsync(h, gymId)).Count);
    }

    [Fact]
    public async Task TheList_ShowsNoToken_AndAWithdrawnInvitation_NoLongerWorks()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, owner) = await GymKit.GymAsync(h);
        var link = Ok<DeviceGymInvitationLink>(await As(h, owner).Invite(gymId, new("Admin"), default));

        var open = Assert.Single(await ListAsync(h, owner, gymId));
        Assert.Equal("Admin", open.Role);
        Assert.DoesNotContain(link.Token, JsonSerializer.Serialize(open), StringComparison.Ordinal);
        Assert.IsType<NoContentResult>(await As(h, owner).Withdraw(gymId, open.Id, default));
        Assert.IsType<NoContentResult>(await As(h, owner).Withdraw(gymId, open.Id, default));

        Assert.Empty(await ListAsync(h, owner, gymId));
        Assert.Equal(404, Status(await As(h, sam).Open(new(link.Token), default)));
    }

    [Fact]
    public async Task AModeratorAndAStranger_InviteNobody_AndABodyThatSaysNothingIsRefused()
    {
        using var h = new WallTestHarness();
        var moderator = await GymKit.AccountAsync(h, "moderator");
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));

        foreach (var who in new[] { moderator, await GymKit.AccountAsync(h, "stranger") })
        {
            Assert.Equal(403, Status(await As(h, who).List(gymId, default)));
            Assert.Equal(403, Status(await As(h, who).Invite(gymId, new("Moderator"), default)));
            Assert.Equal(403, Status(await As(h, who).Withdraw(gymId, Guid.NewGuid(), default)));
        }

        foreach (var role in new[] { null, "Owner", "0" })
        {
            Assert.Equal(400, Status(await As(h, owner).Invite(gymId, new(role), default)));
        }

        Assert.Equal(400, Status(await As(h, owner).Invite(gymId, null, default)));
        Assert.Equal(404, Status(await As(h, owner).Open(null, default)));
        Assert.Equal(400, Status(await As(h, owner).Accept(new(null), default)));
        Assert.Empty(await ListAsync(h, owner, gymId));
    }

    [Fact]
    public async Task OverHttp_EveryRoute_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, owner) = await GymKit.GymAsync(h);
        var token = (await GymKit.ServiceAs(h, owner).InviteAsync(gymId, GymRole.Moderator)).Token;
        await using (var host = await StartAsync(h, owner))
        {
            await host.AnswersAsDescribedAsync("POST", $"/api/v1/gyms/{gymId}/invitations", """{"role":"Moderator"}""");
            await host.AnswersAsDescribedAsync("GET", $"/api/v1/gyms/{gymId}/invitations");
            await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/gyms/{gymId}/invitations/{Guid.NewGuid()}");
        }

        await using (var host = await StartAsync(h, sam))
        {
            await host.AnswersAsDescribedAsync("POST", "/api/v1/gyms/invitations/open", $$"""{"token":"{{token}}"}""");
            await host.AnswersAsDescribedAsync("POST", "/api/v1/gyms/invitations/accept", $$"""{"token":"{{token}}"}""");
        }

        Assert.Contains((sam.Id, GymRole.Moderator), await GymKit.RolesAsync(h, gymId));
    }

    private static Task<AnswerHost> StartAsync(WallTestHarness h, User who) => AnswerHost.StartAsync(h, services => services
        .AddSingleton<IGymInvitationService>(GymKit.ServiceAs(h, who))
        .AddSingleton(new BlocwerkSettings()));

    private static async Task<IReadOnlyList<DeviceGymInvitation>> ListAsync(WallTestHarness h, User who, Guid gymId) =>
        Ok<IReadOnlyList<DeviceGymInvitation>>(await As(h, who).List(gymId, default));

    private static DeviceGymInvitationsController As(WallTestHarness h, User who) => new(GymKit.ServiceAs(h, who), new BlocwerkSettings())
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { Request = { Scheme = "https", Host = new HostString("gym.test") } },
        },
    };
}
