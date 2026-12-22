// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Asking for a gym: who may ask and decide, that only an approval creates the gym, and that one decision counts.</summary>
public sealed class GymRequestTests
{
    private static readonly GymRequestDraft Draft = new(" Blockhaus ", "Freiburg", "https://blockhaus.example", GymRelation.Staff, "I set the routes there.");

    [Fact]
    public async Task ARequest_MakesNoGym_AndTellsTheAppAdminsByPushAndMail()
    {
        using var h = new WallTestHarness();
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var (push, mail) = (Substitute.For<IPushNotificationService>(), Substitute.For<IEmailSender>());
        mail.IsConfigured.Returns(true);

        var asked = await GymKit.RequestsAs(h, sam, push, mail).AskAsync(Draft);

        Assert.Equal(("Blockhaus", GymRequestStatus.Pending, (Guid?)null), (asked.Name, asked.Status, asked.GymId));
        await using var db = h.CreateContext();
        Assert.False(await db.Gyms.AnyAsync());
        await push.Received(1).NotifyGymRequestedAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(admin.Id) && !ids.Contains(sam.Id)));
        await mail.Received(1).SendAsync(
            BlocwerkContact.Email, Arg.Is<string>(s => s.Contains("Blockhaus")), Arg.Any<string>(), Arg.Is<string?>(t => t!.Contains("I set the routes there.")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AFailedMail_OrNoMailServer_NeverFailsTheRequest()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var mail = Substitute.For<IEmailSender>();
        await GymKit.RequestsAs(h, sam, mail: mail).AskAsync(Draft);
        await mail.DidNotReceiveWithAnyArgs().SendAsync(default!, default!, default!, default, default);

        mail.IsConfigured.Returns(true);
        mail.SendAsync(default!, default!, default!, default, default).ReturnsForAnyArgs(Task.FromException(new TimeoutException()));
        await GymKit.RequestsAs(h, sam, mail: mail).AskAsync(Draft);

        Assert.Equal(2, (await GymKit.RequestsAs(h, sam).MineAsync()).Count);
    }

    [Fact]
    public async Task Suspended_NotAgreed_AndTabletCallers_AskNothing_AndADayTakesThree()
    {
        using var h = new WallTestHarness();
        var (sam, fresh, suspended) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "fresh"), await GymKit.AccountAsync(h, "suspended", suspended: true));
        fresh.TermsAcceptedAt = null;
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.RequestsAs(h, suspended).AskAsync(Draft));
        await Assert.ThrowsAsync<TermsNotAcceptedException>(() => GymKit.RequestsAs(h, fresh).AskAsync(Draft));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => GymKit.RequestsAs(h, sam, kiosk: kiosk).AskAsync(Draft));

        for (var i = 0; i < GymRequestService.DailyLimit; i++)
        {
            await GymKit.RequestsAs(h, sam).WithdrawAsync((await GymKit.RequestsAs(h, sam).AskAsync(Draft)).Id);
        }

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymKit.RequestsAs(h, sam).AskAsync(Draft));
        Assert.Equal(GymRequestService.LimitMessage, refused.Message);
        await using var db = h.CreateContext();
        Assert.Equal(GymRequestService.DailyLimit, await db.GymRequests.CountAsync());
    }

    [Theory]
    [InlineData("", "Freiburg", null, "why", GymService.NameAndAddressMessage)]
    [InlineData("Blockhaus", " ", null, "why", GymService.NameAndAddressMessage)]
    [InlineData("Blockhaus", "Freiburg", null, "  ", GymRequestService.ReasonMessage)]
    [InlineData("Blockhaus", "Freiburg", "javascript:alert(1)", "why", GymRequestService.WebsiteMessage)]
    [InlineData("Blockhaus", "Freiburg", "blockhaus.example", "why", GymRequestService.WebsiteMessage)]
    public async Task ABadRequest_IsRefused_WithItsReason(string name, string address, string? website, string reason, string message)
    {
        using var h = new WallTestHarness();
        var service = GymKit.RequestsAs(h, await GymKit.AccountAsync(h, "sam"));

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => service.AskAsync(new GymRequestDraft(name, address, website, GymRelation.Climber, reason)));

        Assert.Equal(message, refused.Message);
    }

    [Fact]
    public async Task OnlyAppAdmins_SeeTheQueueAndDecide_AndAPersonSeesAndTakesBackOnlyTheirOwn()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var (_, gymAdmin) = await GymKit.GymAsync(h, "Other");
        var id = (await GymKit.RequestsAs(h, sam).AskAsync(Draft)).Id;

        foreach (var who in new[] { sam, kim, gymAdmin })
        {
            var service = GymKit.RequestsAs(h, who);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.WaitingAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CountWaitingAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ApproveAsync(id, "Blockhaus", "Freiburg"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DeclineAsync(id, "no"));
        }

        Assert.Empty(await GymKit.RequestsAs(h, kim).MineAsync());
        await Assert.ThrowsAsync<UserFacingException>(() => GymKit.RequestsAs(h, kim).WithdrawAsync(id));
        Assert.Equal(GymRequestStatus.Pending, Assert.Single(await GymKit.RequestsAs(h, sam).MineAsync()).Status);
        await GymKit.RequestsAs(h, sam).WithdrawAsync(id);
        Assert.Equal(GymRequestStatus.Withdrawn, Assert.Single(await GymKit.RequestsAs(h, sam).MineAsync()).Status);
    }

    [Fact]
    public async Task AnApproval_AddsTheGymAsEdited_AndThePersonRunsIt_Once()
    {
        using var h = new WallTestHarness();
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var push = Substitute.For<IPushNotificationService>();
        var id = (await GymKit.RequestsAs(h, sam).AskAsync(Draft)).Id;
        var service = GymKit.RequestsAs(h, admin, push);
        var waiting = Assert.Single(await service.WaitingAsync());
        Assert.Equal(("sam", true, 1), (waiting.AskedBy, waiting.CanApprove, await service.CountWaitingAsync()));

        var gymId = await service.ApproveAsync(id, "Blockhaus Freiburg", "Musterstr. 1, Freiburg");

        var gym = (await GymKit.ServiceAs(h, sam).GetAsync(gymId))!;
        Assert.Equal(("Blockhaus Freiburg", "Musterstr. 1, Freiburg", true, GymRole.Admin), (gym.Name, gym.Address, gym.IsOwner, gym.MyRole));
        await push.Received(1).NotifyGymRequestAnsweredAsync(sam.Id, gymId);
        var mine = Assert.Single(await GymKit.RequestsAs(h, sam).MineAsync());
        Assert.Equal((GymRequestStatus.Approved, (Guid?)gymId), (mine.Status, mine.GymId));

        // Decided once: neither again, nor the other way, nor taken back; and no second gym stays behind.
        await Assert.ThrowsAsync<UserFacingException>(() => service.ApproveAsync(id, "Blockhaus", "Freiburg"));
        await Assert.ThrowsAsync<UserFacingException>(() => service.DeclineAsync(id, "no"));
        await Assert.ThrowsAsync<UserFacingException>(() => GymKit.RequestsAs(h, sam).WithdrawAsync(id));
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.Gyms.CountAsync());
        Assert.Empty(await service.WaitingAsync());
    }

    [Fact]
    public async Task ADecline_NeedsAReason_WhichThePersonReads()
    {
        using var h = new WallTestHarness();
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var push = Substitute.For<IPushNotificationService>();
        var id = (await GymKit.RequestsAs(h, sam).AskAsync(Draft)).Id;
        var service = GymKit.RequestsAs(h, admin, push);
        Assert.Equal(GymRequestService.AnswerMessage, (await Assert.ThrowsAsync<UserFacingException>(() => service.DeclineAsync(id, " "))).Message);

        await service.DeclineAsync(id, "It closed last year.");

        var mine = Assert.Single(await GymKit.RequestsAs(h, sam).MineAsync());
        Assert.Equal((GymRequestStatus.Declined, "It closed last year."), (mine.Status, mine.Answer));
        await push.Received(1).NotifyGymRequestAnsweredAsync(sam.Id, null);
        await using var db = h.CreateContext();
        Assert.False(await db.Gyms.AnyAsync());
    }

    [Fact]
    public async Task ASuspendedPersonsRequest_IsNotApproved_ButCanBeDeclined()
    {
        using var h = new WallTestHarness();
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var id = (await GymKit.RequestsAs(h, sam).AskAsync(Draft)).Id;
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == sam.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, (DateTimeOffset?)DateTimeOffset.UnixEpoch));
        }

        var service = GymKit.RequestsAs(h, admin);
        Assert.False(Assert.Single(await service.WaitingAsync()).CanApprove);
        Assert.Equal(GymRequestService.AccountMessage, (await Assert.ThrowsAsync<UserFacingException>(() => service.ApproveAsync(id, "Blockhaus", "Freiburg"))).Message);
        await service.DeclineAsync(id, "The account is suspended.");

        await using var read = h.CreateContext();
        Assert.False(await read.Gyms.AnyAsync());
    }

    [Fact]
    public async Task ErasedPeoplesRequestsGo_AndAMergeMovesThem()
    {
        using var h = new WallTestHarness();
        var (sam, target, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "target"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var declined = (await GymKit.RequestsAs(h, sam).AskAsync(Draft)).Id;
        await GymKit.RequestsAs(h, admin).DeclineAsync(declined, "no");
        var log = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        await using (var db = h.CreateContext())
        {
            await GymAccountChanges.MergeAsync(db, sam.Id, target.Id);
            await db.SaveChangesAsync();
        }

        Assert.Empty(await GymKit.RequestsAs(h, sam).MineAsync());
        Assert.Single(await GymKit.RequestsAs(h, target).MineAsync());

        await using (var db = h.CreateContext())
        {
            await GymAccountChanges.EraseAsync(db, admin.Id, log, default);
            Assert.Null((await db.GymRequests.AsNoTracking().SingleAsync()).DecidedByUserId);
            await GymAccountChanges.EraseAsync(db, target.Id, log, default);
            Assert.False(await db.GymRequests.AnyAsync());
        }
    }
}
