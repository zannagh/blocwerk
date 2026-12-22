// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary><c>/api/v1/gyms</c> for the companion app: what each route answers, and the status of each refusal.</summary>
public sealed class DeviceGymsControllerTests
{
    [Fact]
    public async Task AGym_IsAdded_Read_Listed_Found_AndChanged()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam", appAdmin: true);
        var body = new DeviceGymRequest { Name = "Blockhaus", Address = "Musterstr. 1, Freiburg" };

        var created = Assert.IsType<ObjectResult>(await As(h, sam).Create(body, default));
        var gym = Assert.IsType<DeviceGym>(created.Value);
        Assert.Equal((201, "Gym", true, "Admin"), (created.StatusCode, gym.Kind, gym.IsOwner, gym.MyRole));

        Assert.Equal(gym, Ok<DeviceGym>(await Reads(h, sam).Get(gym.Id, default)));
        Assert.Contains("Blockhaus", System.Text.Json.JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(await Reads(h, sam).List(ct: default)).Value));
        Assert.Single(Ok<IEnumerable<DeviceGym>>(await Reads(h, sam).Search("block", "freiburg", default)));
        body.Name = "Blockhaus Freiburg";
        Assert.Equal("Blockhaus Freiburg", Ok<DeviceGym>(await As(h, sam).Update(gym.Id, body, default)).Name);
        Assert.IsType<OkObjectResult>(await As(h, sam).Walls(gym.Id, default));
    }

    [Fact]
    public async Task Refusals_Are400_403_And404_WithAMessage()
    {
        using var h = new WallTestHarness();
        var (stranger, suspended) = (await GymKit.AccountAsync(h, "stranger"), await GymKit.AccountAsync(h, "suspended", suspended: true));
        var (gymId, owner) = await GymKit.GymAsync(h);
        var body = new DeviceGymRequest { Name = "Blockhaus", Address = "Freiburg" };

        Refused(await As(h, owner).Create(null, default), 400);
        Refused(await As(h, owner).Create(new DeviceGymRequest { Name = "Fels", Address = "Schwarzwald", Kind = "Crag" }, default), 400, GymService.CragMessage);
        Refused(await As(h, owner).Create(new DeviceGymRequest { Name = "Fels", Address = "Schwarzwald", Kind = "1" }, default), 400);
        Refused(await As(h, owner).Create(new DeviceGymRequest { Name = "Blockhaus" }, default), 400, GymService.NameAndAddressMessage);
        Refused(await As(h, suspended).Create(body, default), 403);
        Refused(await As(h, suspended).Members(gymId, default), 403);
        Refused(await As(h, stranger).Update(gymId, body, default), 403, GymAnswers.MaintainersOnly);
        Refused(await As(h, stranger).Members(gymId, default), 403);
        Refused(await Reads(h, stranger).Get(Guid.NewGuid(), default), 404, GymService.NotFoundMessage);
        Refused(await As(h, stranger).Walls(Guid.NewGuid(), default), 404);
        Refused(await As(h, stranger).Create(body, default), 403, GymService.AppAdminsOnlyMessage);
        var fresh = await GymKit.AccountAsync(h, "fresh", appAdmin: true);
        fresh.TermsAcceptedAt = null;
        var terms = Assert.IsType<ObjectResult>(await As(h, fresh).Create(body, default));
        Assert.Equal((403, Blocwerk.Core.Access.TermsNotAcceptedException.Code), (terms.StatusCode, Assert.IsType<ApiErrorResponse>(terms.Value).Code));
    }

    [Fact]
    public async Task Maintainers_AreSetAndRemoved_ByAdminsOnly_AndTheRoleMustBeAWord()
    {
        using var h = new WallTestHarness();
        var (friend, stranger) = (await GymKit.AccountAsync(h, "friend"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, owner) = await GymKit.GymAsync(h);

        Refused(await As(h, owner).SetMember(gymId, friend.Id, new DeviceGymRoleRequest { Role = "Boss" }, default), 400);
        Refused(await As(h, owner).SetMember(gymId, friend.Id, new DeviceGymRoleRequest { Role = "0" }, default), 400);
        Refused(await As(h, stranger).SetMember(gymId, friend.Id, new DeviceGymRoleRequest { Role = "Admin" }, default), 403);
        Refused(await As(h, owner).SetMember(gymId, Guid.NewGuid(), new DeviceGymRoleRequest { Role = "Admin" }, default), 404, GymService.MemberNotFoundMessage);
        Refused(await As(h, owner).SetMember(gymId, friend.Id, new DeviceGymRoleRequest { Role = "Admin" }, default), 404, GymService.MemberNotFoundMessage);
        await GymKit.JoinAsync(h, owner, gymId, friend, GymRole.Admin);
        Assert.IsType<NoContentResult>(await As(h, owner).SetMember(gymId, friend.Id, new DeviceGymRoleRequest { Role = "moderator" }, default));
        Assert.Equal([(owner.Id, GymRole.Admin), (friend.Id, GymRole.Moderator)], await GymKit.RolesAsync(h, gymId));
        Assert.IsType<OkObjectResult>(await As(h, friend).Members(gymId, default));

        Refused(await As(h, friend).RemoveMember(gymId, owner.Id, default), 403);
        Refused(await As(h, owner).RemoveMember(gymId, owner.Id, default), 400, GymService.OwnerMessage);
        Refused(await As(h, owner).RemoveMember(gymId, stranger.Id, default), 404);
        Assert.IsType<NoContentResult>(await As(h, owner).RemoveMember(gymId, friend.Id, default));
    }

    private static GymReadsController Reads(WallTestHarness h, User who) => new(GymKit.ServiceAs(h, who));

    private static DeviceGymsController As(WallTestHarness h, User who) => new(GymKit.ServiceAs(h, who));

    private static T Ok<T>(IActionResult result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static void Refused(IActionResult result, int status, string? message = null)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        Assert.True(message is null || message == error.Message, error.Message);
    }
}
