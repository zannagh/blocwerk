// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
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
        Refused(await As(h, owner).Create(body, default), 409, GymService.TwinMessage);
        for (var i = 0; i < new GymCreationOptions().MaxPerUser; i++)
        {
            var add = new DeviceGymRequest { Name = $"Own {i}", Address = "Kiel" };
            Assert.Equal(201, Assert.IsType<ObjectResult>(await As(h, stranger).Create(add, default)).StatusCode);
        }

        Refused(await As(h, stranger).Create(body, default), 403, GymService.LimitMessage);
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

    [Fact]
    public async Task ClimbedIn_ListsTheCallersGyms_TheLatestFirst_UpToTheLimit_WithoutHiddenOnes()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var ((older, _), (newer, _), (hidden, _)) = (await GymKit.GymAsync(h, "Older"), await GymKit.GymAsync(h, "Newer"), await GymKit.GymAsync(h, "Hidden"));
        var noon = new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        foreach (var (gymId, day) in new[] { (older, 0), (newer, 1), (hidden, 2) })
        {
            await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send, noon.AddDays(day));
        }

        await GymKit.HideAsync(h, hidden);

        Assert.Equal([newer, older], await ClimbedInAsync(h, sam, 5));
        Assert.Equal([newer], await ClimbedInAsync(h, sam, 1));
        Assert.Empty(await ClimbedInAsync(h, kim, 5));
    }

    [Fact]
    public async Task Mine_ListsTheCallersGyms_ByName_TheirHiddenOnesToo_AndNobodyElses()
    {
        using var h = new WallTestHarness();
        var (friend, climber) = (await GymKit.AccountAsync(h, "friend"), await GymKit.AccountAsync(h, "climber"));
        var ((hidden, owner), (open, other), (foreign, _)) = (await GymKit.GymAsync(h, "Zinne"), await GymKit.GymAsync(h, "Arena"), await GymKit.GymAsync(h, "Cube"));
        await GymKit.JoinAsync(h, owner, hidden, friend, GymRole.Moderator);
        await GymKit.JoinAsync(h, other, open, friend, GymRole.Admin);
        await GymKit.AscentsAs(h, climber).LogAsync(hidden, "6B", AttemptType.Send, DateTimeOffset.UtcNow.AddHours(-1));
        await GymKit.HideAsync(h, hidden);
        await GymKit.HideAsync(h, foreign);

        Assert.Equal([open, hidden], await MineAsync(h, friend));
        Assert.Equal([hidden], await MineAsync(h, owner));

        // Climbing in a gym is no role in it, and a role that was taken away is none any more.
        Assert.Empty(await MineAsync(h, climber));
        Assert.IsType<NoContentResult>(await As(h, owner).RemoveMember(hidden, friend.Id, default));
        Assert.Equal([open], await MineAsync(h, friend));
    }

    [Fact]
    public async Task Mine_SaysWhatTheCallerIs_AndThatAGymIsHidden_AndASuspendedAccountReadsNone()
    {
        using var h = new WallTestHarness();
        var suspended = await GymKit.AccountAsync(h, "suspended", suspended: true);
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (suspended, GymRole.Moderator));
        await GymKit.HideAsync(h, gymId);

        var gym = Assert.Single(Gyms(await As(h, owner).Mine(default)));

        Assert.True(gym.GetProperty("isHidden").GetBoolean() && gym.GetProperty("isOwner").GetBoolean());
        Assert.Equal("Admin", gym.GetProperty("myRole").GetString());
        Assert.Empty(await MineAsync(h, suspended));
        var closed = new DeviceGymsController(GymKit.ServiceAs(h, suspended, PublicWallsSwitch.Off), GymPreferenceTests.As(h, suspended));
        Refused(await closed.Mine(default), 403, GymAnswers.AccountRefused);
    }

    private static async Task<List<Guid>> MineAsync(WallTestHarness h, User who) => Ids(await As(h, who).Mine(default));

    private static async Task<List<Guid>> ClimbedInAsync(WallTestHarness h, User who, int limit) => Ids(await Reads(h, who).ClimbedIn(limit, default));

    private static List<Guid> Ids(IActionResult answer) => Gyms(answer).Select(g => g.GetProperty("id").GetGuid()).ToList();

    private static List<System.Text.Json.JsonElement> Gyms(IActionResult answer)
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var json = System.Text.Json.JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(answer).Value, web);
        return json.GetProperty("gyms").EnumerateArray().ToList();
    }

    private static GymReadsController Reads(WallTestHarness h, User who) => new(GymKit.ServiceAs(h, who), GymPreferenceTests.As(h, who));

    private static DeviceGymsController As(WallTestHarness h, User who) => new(GymKit.ServiceAs(h, who), GymPreferenceTests.As(h, who));

    private static T Ok<T>(IActionResult result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static void Refused(IActionResult result, int status, string? message = null)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        Assert.True(message is null || message == error.Message, error.Message);
    }
}
