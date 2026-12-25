// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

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

        var created = Assert.IsType<ObjectResult>(await As(h, sam).Ask(Body(relation: "staff"), default));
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
        var id = Assert.IsType<DeviceGymSuggestion>(Assert.IsType<ObjectResult>(await As(h, sam).Ask(Body(), default)).Value).Id;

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

        Refused(await As(h, sam).Ask(Body(relation), default), 400, "relation must be Climber, Staff or Operator.");
        Refused(await As(h, sam).Ask(null, default), 400);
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
            Assert.IsType<ObjectResult>(await As(h, sam).Ask(Body(), default));
        }

        Refused(await As(h, sam).Ask(Body(), default), 400, GymRequestService.LimitMessage);
        var terms = Assert.IsType<ObjectResult>(await As(h, fresh).Ask(Body(), default));
        Assert.Equal((403, TermsNotAcceptedException.Code), (terms.StatusCode, Assert.IsType<ApiErrorResponse>(terms.Value).Code));
        const string refusal = "This account can't suggest gyms.";
        Refused(await As(h, suspended).Ask(Body(), default), 403, refusal);
        Refused(await As(h, suspended).Mine(default), 403, refusal);
        Refused(await As(h, suspended).Withdraw(Guid.NewGuid(), default), 403, refusal);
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
