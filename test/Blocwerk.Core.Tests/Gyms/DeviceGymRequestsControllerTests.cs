// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary><c>/api/v1/gyms/requests</c> for the companion app: suggesting a gym, and the caller's own suggestions only.</summary>
public sealed class DeviceGymRequestsControllerTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task ASuggestion_IsAdded_Listed_AndTakenBackOnce_WithoutWhatOnlyAdminsRead()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");

        var created = Assert.IsType<ObjectResult>(await As(h, sam).Ask(Body(relation: "staff")));
        var asked = Assert.IsType<DeviceGymSuggestion>(created.Value);
        Assert.Equal((201, "Blockhaus", "Staff", "Pending"), (created.StatusCode, asked.Name, asked.Relation, asked.Status));

        var listed = Assert.Single(await MineAsync(h, sam));
        Assert.Equal(
            ["id", "name", "address", "website", "relation", "reason", "status", "createdAt", "answer", "gymId"],
            listed.EnumerateObject().Select(p => p.Name));
        Assert.Equal(asked.Id, listed.GetProperty("id").GetGuid());

        Assert.IsType<NoContentResult>(await As(h, sam).Withdraw(asked.Id, default));
        Refused(await As(h, sam).Withdraw(asked.Id, default), 400, GymRequestService.NotWaitingMessage);
        Assert.Equal("Withdrawn", Assert.Single(await MineAsync(h, sam)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task AnotherAccount_NeitherListsNorTakesBackASuggestion()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var id = Assert.IsType<DeviceGymSuggestion>(Assert.IsType<ObjectResult>(await As(h, sam).Ask(Body())).Value).Id;

        Assert.Empty(await MineAsync(h, kim));
        Refused(await As(h, kim).Withdraw(id, default), 400, GymRequestService.NotWaitingMessage);
        Assert.Equal("Pending", Assert.Single(await MineAsync(h, sam)).GetProperty("status").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Owner")]
    [InlineData("1")]
    [InlineData("Staff,Operator")]
    public async Task ARelationThatIsNoName_IsRefused(string? relation)
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");

        Refused(await As(h, sam).Ask(Body(relation)), 400, "relation must be Climber, Staff or Operator.");
        Refused(await As(h, sam).Ask(null), 400);
        Assert.Empty(await MineAsync(h, sam));
    }

    [Fact]
    public async Task TheServicesRefusals_AreSaid_TheDailyLimitTermsAndASuspendedAccount()
    {
        using var h = new WallTestHarness();
        var (sam, fresh, suspended) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "fresh"), await GymKit.AccountAsync(h, "suspended", suspended: true));
        fresh.TermsAcceptedAt = null;

        for (var i = 0; i < GymRequestService.DailyLimit; i++)
        {
            Assert.IsType<ObjectResult>(await As(h, sam).Ask(Body()));
        }

        Refused(await As(h, sam).Ask(Body()), 400, GymRequestService.LimitMessage);
        var terms = Assert.IsType<ObjectResult>(await As(h, fresh).Ask(Body()));
        Assert.Equal((403, TermsNotAcceptedException.Code), (terms.StatusCode, Assert.IsType<ApiErrorResponse>(terms.Value).Code));
        const string refusal = "This account can't suggest gyms.";
        Refused(await As(h, suspended).Ask(Body()), 403, refusal);
        Refused(await As(h, suspended).Mine(default), 403, refusal);
        Refused(await As(h, suspended).Withdraw(Guid.NewGuid(), default), 403, refusal);
    }

    [Fact]
    public async Task APhoneThatGoesAway_StillSuggests_AndTheAppAdminsAreTold()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var push = Substitute.For<IPushNotificationService>();
        var controller = new DeviceGymRequestsController(GymKit.RequestsAs(h, sam, push))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestAborted = new CancellationToken(canceled: true) } },
        };

        Assert.Equal(201, Assert.IsType<ObjectResult>(await controller.Ask(Body())).StatusCode);

        Assert.Single(await MineAsync(h, sam));
        await push.Received(1).NotifyGymRequestedAsync(Arg.Any<IReadOnlyCollection<Guid>>());
    }

    private static DeviceGymSuggestionRequest Body(string? relation = "Climber") =>
        new() { Name = "Blockhaus", Address = "Freiburg", Relation = relation, Reason = "I climb there." };

    private static DeviceGymRequestsController As(WallTestHarness h, User who) => new(GymKit.RequestsAs(h, who));

    private static async Task<List<JsonElement>> MineAsync(WallTestHarness h, User who)
    {
        var answer = Assert.IsType<OkObjectResult>(await As(h, who).Mine(default));
        return JsonSerializer.SerializeToElement(answer.Value, Web).GetProperty("requests").EnumerateArray().ToList();
    }

    private static void Refused(IActionResult result, int status, string? message = null)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        Assert.True(message is null || message == error.Message, error.Message);
    }
}
