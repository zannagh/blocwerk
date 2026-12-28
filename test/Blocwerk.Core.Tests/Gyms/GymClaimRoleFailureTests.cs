// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>An approval whose role cannot be given: nothing is granted, nobody is told, and the claim waits again.</summary>
public sealed class GymClaimRoleFailureTests
{
    private const string Why = "I have set the routes there since March.";

    [Fact]
    public async Task WhenTheHandOverFails_TheClaimWaitsAgain_AndNobodyIsTold()
    {
        using var h = new WallTestHarness();
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        var claimant = Service(h, sam, Substitute.For<IGymHandOverService>(), null);
        var id = (await claimant.ClaimAsync(new GymClaimDraft(gymId, GymRelation.Operator, Why))).Id;

        var handOvers = Substitute.For<IGymHandOverService>();
        handOvers.HandOverAsync(default, default, default, default, default, default).ReturnsForAnyArgs<Task<int>>(_ => throw new InvalidOperationException("the role could not be given"));
        var push = Substitute.For<IPushNotificationService>();
        var asAdmin = Service(h, admin, handOvers, push);

        await Assert.ThrowsAsync<InvalidOperationException>(() => asAdmin.ApproveAsync(id, GymClaimApproval.HandOver));

        await using var db = h.CreateContext();
        var claim = await db.GymClaims.SingleAsync(c => c.Id == id);
        Assert.Equal((GymRequestStatus.Pending, null, null), (claim.Status, claim.DecidedAt, claim.DecidedByUserId));
        Assert.Equal(owner.Id, (await db.Gyms.SingleAsync(g => g.Id == gymId)).OwnerId);
        await push.DidNotReceiveWithAnyArgs().NotifyGymClaimAnsweredAsync(default, default);
        Assert.Single(await asAdmin.WaitingAsync());
    }

    private static GymClaimService Service(WallTestHarness h, Entities.User who, IGymHandOverService handOvers, IPushNotificationService? push)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymClaimService(h.DbContextFactory, current, handOvers, NullLogger<GymClaimService>.Instance, push, null);
    }
}
