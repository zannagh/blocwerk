// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Moderation;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using static Blocwerk.Core.Tests.Public.AccessRequestKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>What the wall's admins see and decide: the queue, approval through the membership path, single use, and the notice.</summary>
public sealed class WallAccessRequestDecisionTests
{
    [Fact]
    public async Task Approve_MakesAPlainMember_ThroughTheMembershipPath_AndRecordsWhoWhenAndWhich()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var sam = await StrangerAsync(h, "sam");
        var push = Substitute.For<IPushNotificationService>();
        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        var id = await PendingIdAsync(h, sam.Id);

        await ServiceAs(h, h.Owner, push: push).DecideAsync(h.WallId, id, AccessRequestAction.Approve);

        Assert.Equal(WallRole.Member, await RoleAsync(h, sam.Id));
        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal((id, AccessRequestStatus.Approved, h.Owner.Id, WallRole.Member), (row.Id, row.Status, row.DecidedByUserId, row.GrantedRole));
        Assert.NotNull(row.DecidedAt);
        await using var db = h.CreateContext();
        Assert.Single(await db.ActivityLog.Where(a => a.WallId == h.WallId && a.Type == ActivityType.MemberJoined && a.UserId == sam.Id).ToListAsync());
        await push.Received(1).NotifyMemberJoinedAsync(h.WallId, sam.Id);
    }

    [Fact]
    public async Task ApproveAsGuest_MakesAGuest_AndAFormerGuestIsAGuestEitherWay()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var sam = await StrangerAsync(h, "sam");
        var kim = await StrangerAsync(h, "kim");
        await using (var db = h.CreateContext())
        {
            db.WallFormerGuests.Add(new WallFormerGuest { WallId = h.WallId, UserId = kim.Id });
            await db.SaveChangesAsync();
        }

        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        await ServiceAs(h, kim).RequestAsync(h.WallId, null, null, showsAccount: true);
        await ServiceAs(h, h.Owner).DecideAsync(h.WallId, await PendingIdAsync(h, sam.Id), AccessRequestAction.ApproveAsGuest);
        await ServiceAs(h, h.Owner).DecideAsync(h.WallId, await PendingIdAsync(h, kim.Id), AccessRequestAction.Approve);

        Assert.Equal(WallRole.Guest, await RoleAsync(h, sam.Id));
        Assert.Equal(WallRole.Guest, await RoleAsync(h, kim.Id));
    }

    [Fact]
    public async Task ARequest_DecidesOnce_AndADeclinedOneCanNotBeApprovedLater()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var sam = await StrangerAsync(h, "sam");
        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        var id = await PendingIdAsync(h, sam.Id);
        var admin = ServiceAs(h, h.Owner);

        await admin.DecideAsync(h.WallId, id, AccessRequestAction.Decline);
        var again = await Assert.ThrowsAsync<UserFacingException>(() => admin.DecideAsync(h.WallId, id, AccessRequestAction.Approve));

        Assert.Equal(WallAccessRequestService.AlreadyDecided, again.Message);
        Assert.Null(await RoleAsync(h, sam.Id));
        Assert.Equal(AccessRequestStatus.Declined, Assert.Single(await RowsAsync(h)).Status);
    }

    [Fact]
    public async Task OnlyTheWallsAdmins_DecideAndReadTheQueue_AMemberIsRefused_AStrangerLearnsNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var sam = await StrangerAsync(h, "sam");
        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        var id = await PendingIdAsync(h, sam.Id);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var admin = await h.AddMemberAsync("admin@test", WallRole.Admin);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, member).PendingAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, member).DecideAsync(h.WallId, id, AccessRequestAction.Approve));
        await Assert.ThrowsAsync<AccessRequestsUnavailableException>(() => ServiceAs(h, sam).PendingAsync(h.WallId));
        await Assert.ThrowsAsync<AccessRequestsUnavailableException>(() => ServiceAs(h, sam).DecideAsync(h.WallId, id, AccessRequestAction.Approve));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, null).PendingAsync(h.WallId));
        Assert.Single(await ServiceAs(h, admin).PendingAsync(h.WallId));
        Assert.Null(await RoleAsync(h, sam.Id));
    }

    [Fact]
    public async Task TheQueue_NamesTheRequesterOnlyWhenTheyShareTheirInfo_ElseTheirOwnChoice_AndNeverTheEmail()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var open = await StrangerAsync(h, "Openo", sharesInfo: true);
        var chosen = await StrangerAsync(h, "Realname Chosen");
        var silent = await StrangerAsync(h, "Realname Silent");
        await ServiceAs(h, open).RequestAsync(h.WallId, "hello", "Alias");
        await ServiceAs(h, chosen).RequestAsync(h.WallId, null, "Sam from Sundays");
        await using (var db = h.CreateContext())
        {
            // Made before a name was asked for.
            db.WallAccessRequests.Add(new WallAccessRequest { WallId = h.WallId, UserId = silent.Id, CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }


        var items = await ServiceAs(h, h.Owner).PendingAsync(h.WallId);

        Assert.Equal(["Openo", "Sam from Sundays", AccessRequestRules.PrivateName], items.Select(i => i.Name));
        Assert.Equal([false, true, false], items.Select(i => i.NameIsTheirOwnChoice));
        var json = JsonSerializer.Serialize(items);
        Assert.DoesNotContain("secret.example", json);
        Assert.DoesNotContain("Realname", json);
        foreach (var user in new[] { open, chosen, silent })
        {
            Assert.DoesNotContain(user.Id.ToString(), json);
        }
    }

    [Fact]
    public async Task AWallsAdmins_GetOnePushAnHour_ThatNamesNobody_AndTheNextHourGetsAnother()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var push = Substitute.For<IPushNotificationService>();
        var clock = new MovableClock(Start);
        foreach (var name in new[] { "a", "b", "c" })
        {
            await ServiceAs(h, await StrangerAsync(h, name), clock, push).RequestAsync(h.WallId, "a note with a name", null, showsAccount: true);
        }

        await push.Received(1).NotifyAccessRequestedAsync(h.WallId, "Test Wall", 1, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(h.Owner.Id)));
        clock.Now = Start.AddMinutes(61);
        await ServiceAs(h, await StrangerAsync(h, "d"), clock, push).RequestAsync(h.WallId, null, null, showsAccount: true);

        await push.Received(1).NotifyAccessRequestedAsync(h.WallId, "Test Wall", 4, Arg.Any<IReadOnlyCollection<Guid>>());
        await push.Received(2).NotifyAccessRequestedAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<IReadOnlyCollection<Guid>>());
    }

    [Fact]
    public async Task ErasingTheRequestersAccount_DeletesTheirRequests_AndOnlyTheirs()
    {
        using var h = new WallTestHarness();
        var fixture = await DeletionFixture.CreateAsync(h);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var other = await StrangerAsync(h, "other");
        await using (var db = h.CreateContext())
        {
            db.WallAccessRequests.Add(new WallAccessRequest { WallId = h.WallId, UserId = fixture.LeaverId, Note = "my note", ShownName = "Leaver" });
            db.WallAccessRequests.Add(new WallAccessRequest { WallId = h.WallId, UserId = other.Id, Note = "theirs" });
            await db.SaveChangesAsync();
        }

        await fixture.Service.DeleteAsync(fixture.LeaverId);

        var left = Assert.Single(await RowsAsync(h));
        Assert.Equal(other.Id, left.UserId);
    }

    [Fact]
    public async Task AMerge_KeepsABlockOnTheAccountThatStays_AndDropsTheRest()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var source = await StrangerAsync(h, "source");
        var target = await StrangerAsync(h, "target");
        var other = await PublicWallAsync(h);
        await using (var db = h.CreateContext())
        {
            db.WallAccessRequests.Add(new WallAccessRequest { WallId = h.WallId, UserId = source.Id, Status = AccessRequestStatus.Blocked });
            db.WallAccessRequests.Add(new WallAccessRequest { WallId = other, UserId = source.Id, Status = AccessRequestStatus.Pending });
            await db.SaveChangesAsync();
            await AccessRequestMerge.MergeAsync(db, source.Id, target.Id);
            await db.SaveChangesAsync();
        }

        var left = Assert.Single(await RowsAsync(h));
        Assert.Equal((target.Id, AccessRequestStatus.Blocked, h.WallId), (left.UserId, left.Status, left.WallId));
    }

    [Theory]
    [InlineData(AccessRequestAction.Approve)]
    [InlineData(AccessRequestAction.ApproveAsGuest)]
    [InlineData(AccessRequestAction.Decline)]
    [InlineData(AccessRequestAction.DeclineAndBlock)]
    public async Task ADecision_ClearsTheNoteAndTheName_AndKeepsWhatTheCoolDownNeeds(AccessRequestAction action)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var sam = await StrangerAsync(h, "sam");
        await ServiceAs(h, sam).RequestAsync(h.WallId, "a private note", "Sam");

        await ServiceAs(h, h.Owner).DecideAsync(h.WallId, await PendingIdAsync(h, sam.Id), action);

        var row = Assert.Single(await RowsAsync(h));
        Assert.Null(row.Note);
        Assert.Null(row.ShownName);
        Assert.NotEqual(AccessRequestStatus.Pending, row.Status);
        Assert.NotNull(row.DecidedAt);
    }

    [Fact]
    public async Task RemovingAReportedRequest_DeclinesIt_AndClearsItsNoteAndName()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var sam = await StrangerAsync(h, "sam");
        await ServiceAs(h, sam).RequestAsync(h.WallId, "rude note", "Sam");
        var id = await PendingIdAsync(h, sam.Id);
        var reports = ModerationScenario.Reports(h);
        var report = await reports.FileAsync(new ContentReportRequest(ReportTargetKind.AccessRequest, id, h.WallId, ReportReason.Offensive, null));

        await reports.RemoveAsync(h.WallId, report.Id);

        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal((AccessRequestStatus.Declined, null, null), (row.Status, row.Note, row.ShownName));
        Assert.Equal(h.Owner.Id, row.DecidedByUserId);
    }
}
