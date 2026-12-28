// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Claiming a gym that exists: who may claim and decide, and what an approval gives.</summary>
public sealed class GymClaimTests
{
    private const string Why = "I have set the routes there since March.";

    [Fact]
    public async Task AClaim_ChangesNothing_AndTellsTheAppAdmins()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var push = Substitute.For<IPushNotificationService>();

        var claimed = await ClaimsAs(h, sam, push).ClaimAsync(new GymClaimDraft(gymId, GymRelation.Staff, " " + Why + " "));

        Assert.Equal(("Blockhaus", GymRequestStatus.Pending, Why), (claimed.GymName, claimed.Status, claimed.Reason));
        Assert.Equal([GymRole.Admin], await RolesAsync(h, gymId, owner.Id));
        Assert.Empty(await RolesAsync(h, gymId, sam.Id));
        await push.Received(1).NotifyGymClaimedAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(admin.Id) && !ids.Contains(sam.Id)));
        Assert.Equal(claimed.Id, Assert.Single(await ClaimsAs(h, sam).MineAsync()).Id);
    }

    [Fact]
    public async Task ABadClaim_IsRefused_WithItsReason()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        var sam = await GymKit.AccountAsync(h, "sam");
        var service = ClaimsAs(h, sam);

        await Refused(service, new GymClaimDraft(gymId, GymRelation.Staff, "  "), GymClaimService.ReasonMessage);
        await Refused(service, new GymClaimDraft(gymId, GymRelation.Staff, new string('x', 1001)), GymClaimService.ReasonMessage);
        await Refused(service, new GymClaimDraft(Guid.NewGuid(), GymRelation.Staff, Why), GymClaimService.GymMessage);
        await Refused(ClaimsAs(h, owner), new GymClaimDraft(gymId, GymRelation.Operator, Why), GymClaimService.AlreadyMessage);

        await service.ClaimAsync(new GymClaimDraft(gymId, GymRelation.Staff, Why));
        await Refused(service, new GymClaimDraft(gymId, GymRelation.Staff, Why), GymClaimService.WaitingMessage);
    }

    [Fact]
    public async Task AHiddenGym_CannotBeClaimed_AndADayTakesThree()
    {
        using var h = new WallTestHarness();
        var (hidden, _) = await GymKit.GymAsync(h, "Hidden");
        await using (var db = h.CreateContext())
        {
            await db.Gyms.Where(g => g.Id == hidden).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsHidden, true));
        }

        var sam = await GymKit.AccountAsync(h, "sam");
        await Refused(ClaimsAs(h, sam), new GymClaimDraft(hidden, GymRelation.Staff, Why), GymClaimService.GymMessage);

        for (var i = 0; i < GymClaimService.DailyLimit; i++)
        {
            var (gymId, _) = await GymKit.GymAsync(h, "Gym " + i);
            var claim = await ClaimsAs(h, sam).ClaimAsync(new GymClaimDraft(gymId, GymRelation.Climber, Why));
            await ClaimsAs(h, sam).WithdrawAsync(claim.Id);
        }

        var (another, _) = await GymKit.GymAsync(h, "Another");
        await Refused(ClaimsAs(h, sam), new GymClaimDraft(another, GymRelation.Climber, Why), GymClaimService.LimitMessage);
    }

    [Fact]
    public async Task Suspended_NotAgreed_AndTabletCallers_ClaimNothing()
    {
        using var h = new WallTestHarness();
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");
        var (fresh, suspended) = (await GymKit.AccountAsync(h, "fresh"), await GymKit.AccountAsync(h, "suspended", suspended: true));
        fresh.TermsAcceptedAt = null;
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var draft = new GymClaimDraft(gymId, GymRelation.Staff, Why);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ClaimsAs(h, suspended).ClaimAsync(draft));
        await Assert.ThrowsAsync<TermsNotAcceptedException>(() => ClaimsAs(h, fresh).ClaimAsync(draft));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => ClaimsAs(h, fresh, kiosk: kiosk).ClaimAsync(draft));
    }

    [Fact]
    public async Task OnlyAppAdmins_SeeTheQueueAndDecide_AndAPersonTakesBackOnlyTheirOwn()
    {
        using var h = new WallTestHarness();
        var (gymId, gymAdmin) = await GymKit.GymAsync(h, "Blockhaus");
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var id = (await ClaimsAs(h, sam).ClaimAsync(new GymClaimDraft(gymId, GymRelation.Staff, Why))).Id;

        foreach (var who in new[] { sam, kim, gymAdmin })
        {
            var service = ClaimsAs(h, who);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.WaitingAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CountWaitingAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ApproveAsync(id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DeclineAsync(id, "no"));
        }

        Assert.Empty(await ClaimsAs(h, kim).MineAsync());
        await Assert.ThrowsAsync<UserFacingException>(() => ClaimsAs(h, kim).WithdrawAsync(id));
        await ClaimsAs(h, sam).WithdrawAsync(id);
        Assert.Equal(GymRequestStatus.Withdrawn, Assert.Single(await ClaimsAs(h, sam).MineAsync()).Status);
    }

    [Fact]
    public async Task AnApproval_AddsTheClaimantAsAdmin_NextToTheCurrentOnes_Once()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var push = Substitute.For<IPushNotificationService>();
        var id = (await ClaimsAs(h, sam).ClaimAsync(new GymClaimDraft(gymId, GymRelation.Operator, Why))).Id;
        var service = ClaimsAs(h, admin, push);
        var waiting = Assert.Single(await service.WaitingAsync());
        Assert.Equal(("sam", true, 1, owner.Name), (waiting.AskedBy, waiting.CanApprove, await service.CountWaitingAsync(), Assert.Single(waiting.Maintainers!)));

        await service.ApproveAsync(id);

        Assert.Equal([GymRole.Admin], await RolesAsync(h, gymId, sam.Id));
        Assert.Equal([GymRole.Admin], await RolesAsync(h, gymId, owner.Id));
        await using var db = h.CreateContext();
        Assert.Equal(owner.Id, (await db.Gyms.SingleAsync(g => g.Id == gymId)).OwnerId);
        Assert.Contains(await db.GymLog.ToListAsync(), e => e.GymId == gymId && e.SubjectUserId == sam.Id && e.Type == GymLogType.MemberSet && e.ActorId == admin.Id);
        await push.Received(1).NotifyGymClaimAnsweredAsync(sam.Id, gymId);
        Assert.Equal(GymRequestStatus.Approved, Assert.Single(await ClaimsAs(h, sam).MineAsync()).Status);

        // Decided once: neither again, nor the other way, nor taken back.
        await Assert.ThrowsAsync<UserFacingException>(() => service.ApproveAsync(id));
        await Assert.ThrowsAsync<UserFacingException>(() => service.DeclineAsync(id, "no"));
        await Assert.ThrowsAsync<UserFacingException>(() => ClaimsAs(h, sam).WithdrawAsync(id));
    }

    [Fact]
    public async Task AModerator_WhoClaims_BecomesAnAdmin()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (sam, GymRole.Moderator));
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        var id = (await ClaimsAs(h, sam).ClaimAsync(new GymClaimDraft(gymId, GymRelation.Staff, Why))).Id;

        await ClaimsAs(h, admin).ApproveAsync(id);

        Assert.Equal([GymRole.Admin], await RolesAsync(h, gymId, sam.Id));
    }

    [Fact]
    public async Task AHandOver_TellsTheClaimantOnce_AndTheDemotedAdmins()
    {
        using var h = new WallTestHarness();
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (kim, GymRole.Admin));
        var push = Substitute.For<IPushNotificationService>();
        var claim = (await ClaimsAs(h, sam).ClaimAsync(new GymClaimDraft(gymId, GymRelation.Operator, Why))).Id;

        await ClaimsAs(h, admin, push).ApproveAsync(claim, GymClaimApproval.HandOver);

        await push.Received(1).NotifyGymClaimAnsweredAsync(sam.Id, gymId);
        await push.DidNotReceiveWithAnyArgs().NotifyGymHandedOverAsync(default, default);
        await push.Received(1).NotifyGymDemotedAsync(gymId, Arg.Is<IReadOnlyCollection<Guid>>(p => p.Order().SequenceEqual(new[] { owner.Id, kim.Id }.Order())));
    }

    [Fact]
    public async Task AHandOver_MakesTheClaimantOwner_AndTheOtherAdminsModerators_OrRemovesThem()
    {
        using var h = new WallTestHarness();
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (kim, GymRole.Admin));
        var (aloneId, aloneOwner) = await GymKit.GymAsync(h, "Alone", (kim, GymRole.Admin), (await GymKit.AccountAsync(h, "mod"), GymRole.Moderator));
        var first = (await ClaimsAs(h, sam).ClaimAsync(new GymClaimDraft(gymId, GymRelation.Operator, Why))).Id;
        var second = (await ClaimsAs(h, sam).ClaimAsync(new GymClaimDraft(aloneId, GymRelation.Operator, Why))).Id;

        await ClaimsAs(h, admin).ApproveAsync(first, GymClaimApproval.HandOver);
        await ClaimsAs(h, admin).ApproveAsync(second, GymClaimApproval.HandOverAlone);

        await using var db = h.CreateContext();
        Assert.Equal(sam.Id, (await db.Gyms.SingleAsync(g => g.Id == gymId)).OwnerId);
        Assert.Equal([GymRole.Admin], await RolesAsync(h, gymId, sam.Id));
        Assert.Equal([GymRole.Moderator], await RolesAsync(h, gymId, owner.Id));
        Assert.Equal([GymRole.Moderator], await RolesAsync(h, gymId, kim.Id));
        Assert.Equal([GymRole.Admin], await RolesAsync(h, aloneId, sam.Id));
        Assert.Empty(await RolesAsync(h, aloneId, aloneOwner.Id));
        Assert.Empty(await RolesAsync(h, aloneId, kim.Id));
        Assert.Equal(sam.Id, (await db.Gyms.SingleAsync(g => g.Id == aloneId)).OwnerId);
    }

    [Fact]
    public async Task ADecline_NeedsAReason_AndTheClaimantReadsIt_AndASuspendedClaimantCannotBeApproved()
    {
        using var h = new WallTestHarness();
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");
        var (sam, kim, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var push = Substitute.For<IPushNotificationService>();
        var id = (await ClaimsAs(h, sam).ClaimAsync(new GymClaimDraft(gymId, GymRelation.Climber, Why))).Id;
        var other = (await ClaimsAs(h, kim).ClaimAsync(new GymClaimDraft(gymId, GymRelation.Climber, Why))).Id;
        var service = ClaimsAs(h, admin, push);

        await Assert.ThrowsAsync<UserFacingException>(() => service.DeclineAsync(id, " "));
        await service.DeclineAsync(id, "We know the owner and he did not ask for it.");

        var mine = Assert.Single(await ClaimsAs(h, sam).MineAsync());
        Assert.Equal((GymRequestStatus.Declined, "We know the owner and he did not ask for it."), (mine.Status, mine.Answer));
        await push.Received(1).NotifyGymClaimAnsweredAsync(sam.Id, null);
        Assert.Empty(await RolesAsync(h, gymId, sam.Id));

        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == kim.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
        }

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => service.ApproveAsync(other));
        Assert.Equal(GymClaimService.AccountMessage, refused.Message);
        Assert.Equal(GymRequestStatus.Pending, (await service.WaitingAsync()).Single().Status);
    }

    private static async Task Refused(IGymClaimService service, GymClaimDraft draft, string message) =>
        Assert.Equal(message, (await Assert.ThrowsAsync<UserFacingException>(() => service.ClaimAsync(draft))).Message);

    private static GymClaimService ClaimsAs(WallTestHarness h, User who, IPushNotificationService? push = null, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymClaimService(h.DbContextFactory, current, GymKit.HandOversAs(h, who, push), NullLogger<GymClaimService>.Instance, push, kiosk);
    }

    private static async Task<GymRole[]> RolesAsync(WallTestHarness h, Guid gymId, Guid userId)
    {
        await using var db = h.CreateContext();
        return await db.GymMembers.Where(m => m.GymId == gymId && m.UserId == userId).Select(m => m.Role).ToArrayAsync();
    }
}
