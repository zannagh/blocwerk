// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary><c>/api/v1/gyms/claims</c> for the companion app: claim, list and take back, and the status of each refusal.</summary>
public sealed class DeviceGymClaimsControllerTests
{
    private const string Why = "I have set the routes there since March.";

    [Fact]
    public async Task AClaim_IsMade_Listed_AndTakenBack()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");

        var made = Assert.IsType<ObjectResult>(await As(h, sam).Claim(gymId, new DeviceGymClaimBody { Relation = "operator", Reason = Why }));
        var claim = Assert.IsType<DeviceGymClaim>(made.Value);
        Assert.Equal((201, gymId, "Operator", "Pending", Why), (made.StatusCode, claim.GymId, claim.Relation, claim.Status, claim.Reason));

        var listed = System.Text.Json.JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(await As(h, sam).Mine(default)).Value);
        Assert.Contains(claim.Id.ToString(), listed, StringComparison.Ordinal);

        Assert.IsType<NoContentResult>(await As(h, sam).Withdraw(claim.Id, default));
        Assert.Contains("Withdrawn", System.Text.Json.JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(await As(h, sam).Mine(default)).Value), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refusals_Are400_And403_WithAMessage()
    {
        using var h = new WallTestHarness();
        var (sam, suspended, other) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "suspended", suspended: true), await GymKit.AccountAsync(h, "other"));
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");

        // The relation is a word, never a number, and the body is needed.
        Refused(await As(h, sam).Claim(gymId, null), 400);
        Refused(await As(h, sam).Claim(gymId, new DeviceGymClaimBody { Relation = "1", Reason = Why }), 400);
        Refused(await As(h, sam).Claim(gymId, new DeviceGymClaimBody { Relation = "Boss", Reason = Why }), 400);
        Refused(await As(h, sam).Claim(gymId, new DeviceGymClaimBody { Relation = "Staff", Reason = " " }), 400, GymClaimService.ReasonMessage);
        Refused(await As(h, sam).Claim(Guid.NewGuid(), new DeviceGymClaimBody { Relation = "Staff", Reason = Why }), 400, GymClaimService.GymMessage);
        Refused(await As(h, owner).Claim(gymId, new DeviceGymClaimBody { Relation = "Staff", Reason = Why }), 400, GymClaimService.AlreadyMessage);
        Refused(await As(h, suspended).Claim(gymId, new DeviceGymClaimBody { Relation = "Staff", Reason = Why }), 403);
        Refused(await As(h, suspended).Mine(default), 403);

        // Twice for the same gym, and somebody else's claim is not theirs to take back.
        var claim = Assert.IsType<DeviceGymClaim>(Assert.IsType<ObjectResult>(await As(h, sam).Claim(gymId, new DeviceGymClaimBody { Relation = "Staff", Reason = Why })).Value);
        Refused(await As(h, sam).Claim(gymId, new DeviceGymClaimBody { Relation = "Staff", Reason = Why }), 400, GymClaimService.WaitingMessage);
        Refused(await As(h, other).Withdraw(claim.Id, default), 400);
    }

    private static DeviceGymClaimsController As(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new DeviceGymClaimsController(new GymClaimService(
            h.DbContextFactory, current, GymKit.HandOversAs(h, who), NullLogger<GymClaimService>.Instance, null, null));
    }

    private static void Refused(IActionResult result, int status, string? message = null)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        Assert.True(message is null || message == error.Message, error.Message);
    }
}
