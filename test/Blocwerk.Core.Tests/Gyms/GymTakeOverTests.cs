// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Administration;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using GymPage = Blocwerk.Web.Components.Pages.Gyms.GymPage;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym is handed over and, when the app admin chooses so, nobody else keeps a role in it. And its log, which says what to give back.</summary>
public sealed class GymTakeOverTests
{
    [Fact]
    public async Task Alone_EverybodyElseLosesTheirRole_AlsoSomebodyHidden_AndTheLogKeepsWhichItWas()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (root, official) = (await GymKit.AccountAsync(h, "root", appAdmin: true), await GymKit.AccountAsync(h, "official"));
        var (mod, hidden) = (await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "hidden"));
        var (gymId, former) = await GymKit.GymAsync(h, "Blockhaus", (mod, GymRole.Moderator), (hidden, GymRole.Admin));
        await GymKit.PutWallIntoAsync(h, gymId);
        h.DbContextFactory.HiddenAccountIds = [hidden.Id];

        var outcome = await GymKit.ServiceAs(h, root).HandOverAsync(gymId, official.Id, alone: true);

        Assert.True(outcome.NewMaintainer);
        Guid[] lost = [former.Id, mod.Id, hidden.Id];
        Assert.Equal(lost.Order(), outcome.LostRole.Order());
        await using var db = h.CreateContext();
        Assert.Equal([(official.Id, GymRole.Admin)], (await db.GymMembers.IgnoreQueryFilters().Where(m => m.GymId == gymId).ToListAsync()).Select(m => (m.UserId, m.Role)));
        var taken = await db.GymLog.Where(e => e.GymId == gymId && e.Type == GymLogType.MemberRemoved).ToListAsync();
        Assert.Equal(
            new (Guid?, string?)[] { (former.Id, "Admin"), (mod.Id, "Moderator"), (hidden.Id, "Admin") }.Order(),
            taken.Select(e => (e.SubjectUserId, e.Details)).Order());
        Assert.All(taken, e => Assert.Equal(root.Id, e.ActorId));

        // Whoever has a wall of the gym open decides their access again now, each of them.
        var told = await db.WallChanges.Where(c => c.Kind == FeedKinds.MemberChanged && c.WallId == h.WallId).Select(c => c.EntityId).ToListAsync();
        Assert.All(lost, id => Assert.Contains(id, told));
    }

    [Fact]
    public async Task Alone_AnOpenInvitationStopsWorking_AndOtherwiseItStays()
    {
        using var h = new WallTestHarness();
        var (root, official, friend) = (await GymKit.AccountAsync(h, "root", appAdmin: true), await GymKit.AccountAsync(h, "official"), await GymKit.AccountAsync(h, "friend"));
        var (gymId, former) = await GymKit.GymAsync(h);
        var token = (await GymKit.ServiceAs(h, former).InviteAsync(gymId, GymRole.Admin)).Token;

        var first = await GymKit.ServiceAs(h, root).HandOverAsync(gymId, official.Id);
        Assert.Empty(first.LostRole);
        Assert.NotNull(await GymKit.ServiceAs(h, friend).InvitationAsync(token));
        Assert.Contains((former.Id, GymRole.Admin), await GymKit.RolesAsync(h, gymId));

        // Chosen only afterwards: the gym is theirs already, and the others still go.
        var second = await GymKit.ServiceAs(h, root).HandOverAsync(gymId, official.Id, alone: true);
        Assert.False(second.NewMaintainer);
        Assert.Equal([former.Id], second.LostRole);
        await Assert.ThrowsAsync<UserFacingException>(() => GymKit.ServiceAs(h, friend).AcceptInvitationAsync(token));
        await using var db = h.CreateContext();
        Assert.Empty(await db.GymInvitations.ToListAsync());
    }

    [Fact]
    public async Task EverybodyWhoLosesTheirRole_IsTold_AndOnlyThey()
    {
        using var h = new WallTestHarness();
        var push = Substitute.For<IPushNotificationService>();
        var service = GymKit.HandOversAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true), push);
        var (gymId, former) = await GymKit.GymAsync(h);
        var ben = await GymKit.AccountAsync(h, "ben");

        Assert.Equal(0, await service.HandOverAsync(gymId, ben.Id));
        await push.DidNotReceiveWithAnyArgs().NotifyGymRoleEndedAsync(default, null!);
        Assert.Equal(1, await service.HandOverAsync(gymId, ben.Id, alone: true));

        await push.Received(1).NotifyGymRoleEndedAsync(gymId, Arg.Is<IReadOnlyCollection<Guid>>(p => p.SequenceEqual(new[] { former.Id })));
        await push.Received(1).NotifyGymHandedOverAsync(ben.Id, gymId);
    }

    [Fact]
    public async Task TheNotice_NamesTheGymAndWhereToWrite_AndNotWhoRunsItNow()
    {
        using var h = new WallTestHarness();
        var (gymId, former) = await GymKit.GymAsync(h);
        await using (var db = h.CreateContext())
        {
            db.PushSubscriptions.Add(new PushSubscription { UserId = former.Id, Endpoint = "https://push.test/1", P256dh = "k", Auth = "a" });
            await db.SaveChangesAsync();
        }

        var sent = Assert.Single(await GymSectionPushTests.SentAsync(h, push => push.NotifyGymRoleEndedAsync(gymId, [former.Id])));

        Assert.Contains("You no longer help run Blockhaus. Questions: info@blocwerk.app", sent, StringComparison.Ordinal);
        Assert.Contains($"\"url\":\"/gyms/{gymId}\"", sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnThePage_TheChoiceIsOff_AndTheQuestionSaysWhatItDoes()
    {
        using var h = new WallTestHarness();
        var admin = await GymKit.AccountAsync(h, "root", appAdmin: true);
        var mod = await GymKit.AccountAsync(h, "mod");
        var ben = await GymKit.AccountAsync(h, "ben");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (mod, GymRole.Moderator));

        var kit = await GymPageKit.RenderAsync<GymRequests>(h, admin, "administration/gym-requests");
        var panel = kit.The<GymHandOver>();
        panel.GymName = "Block";
        await panel.FindGymsAsync();
        Assert.Equal("Run by owner-of-Blockhaus, with 1 other who has a role", GymHandOver.RunBy(panel.Found!.Single()));
        await panel.PickAsync(panel.Found!.Single());
        Assert.Empty(panel.Log!);
        var person = new GymHandOverPerson(ben.Id, "ben", DateTimeOffset.UtcNow);
        Assert.Null(panel.AloneFor);
        Assert.Contains("stays one of its admins", panel.Question(panel.Picked!, person), StringComparison.Ordinal);

        // Chosen for one person: neither the question about another nor the one after a failure starts with it.
        var gone = new GymHandOverPerson(Guid.NewGuid(), "gone", DateTimeOffset.UtcNow);
        panel.AloneFor = gone.Id;
        Assert.Contains("Everybody else who runs it or helps loses their role", panel.Question(panel.Picked!, gone), StringComparison.Ordinal);
        Assert.Contains("stays one of its admins", panel.Question(panel.Picked!, person), StringComparison.Ordinal);
        await panel.HandOverAsync(panel.Picked!, gone);
        Assert.NotNull(panel.Error);
        Assert.Contains("stays one of its admins", panel.Question(panel.Picked!, gone), StringComparison.Ordinal);
        panel.AloneFor = person.Id;

        await panel.HandOverAsync(panel.Picked!, person);

        Assert.Equal("ben runs Blockhaus now. 2 others lost their role. They get a notification if they have them on.", panel.Done);
        Assert.Null(panel.AloneFor);
        Assert.Equal([(ben.Id, GymRole.Admin)], await GymKit.RolesAsync(h, gymId));
        await panel.PickAsync(panel.Found!.Single());
        var said = panel.Log!.Select(GymLogText.Of).ToList();
        Assert.Contains("root handed the gym over to ben. Before that it was run by owner-of-Blockhaus.", said);
        Assert.Contains("root took mod's role away: moderator.", said);
        Assert.Contains("root took owner-of-Blockhaus's role away: admin.", said);
    }

    [Fact]
    public async Task TheLog_LeavesOutSingleBouldersMarkedAsGone_AndNamesNoDeletedAccount()
    {
        using var h = new WallTestHarness();
        var root = await GymKit.AccountAsync(h, "root", appAdmin: true);
        var (gymId, owner) = await GymKit.GymAsync(h);
        await using (var db = h.CreateContext())
        {
            var at = DateTimeOffset.UtcNow;
            db.GymLog.AddRange(
                new GymLogEntry { GymId = gymId, ActorId = owner.Id, Type = GymLogType.BoulderArchived, Timestamp = at },
                new GymLogEntry { GymId = gymId, ActorId = owner.Id, Type = GymLogType.SectionAdded, Details = "Cave", Timestamp = at.AddMinutes(-1) },
                new GymLogEntry { GymId = gymId, ActorId = Guid.NewGuid(), SubjectUserId = owner.Id, Type = GymLogType.MemberSet, Details = "Admin by invitation", Timestamp = at.AddMinutes(-2) },
                new GymLogEntry { GymId = gymId, ActorId = Blocwerk.Core.Helpers.GhostUser.Id, Type = GymLogType.Hidden, Details = "owner erased", Timestamp = at.AddMinutes(-3) },
                new GymLogEntry { GymId = Guid.NewGuid(), ActorId = owner.Id, Type = GymLogType.Shown, Timestamp = at });
            await db.SaveChangesAsync();
        }

        Assert.Equal(
            [
                "owner-of-Blockhaus added the section Cave.",
                "a deleted account made owner-of-Blockhaus an admin by invitation.",
                "Hidden, because nobody was left to run it.",
            ],
            (await GymKit.HandOversAs(h, root).LogAsync(gymId)).Select(GymLogText.Of));
    }

    [Fact]
    public async Task TheGymsPage_TellsWhoeverDoesNotRunIt_HowToTakeItOver()
    {
        using var h = new WallTestHarness();
        var climber = await GymKit.AccountAsync(h, "climber");
        var (gymId, owner) = await GymKit.GymAsync(h, "Block & Co");
        var at = new Dictionary<string, object?> { ["GymId"] = gymId };

        var seen = (await GymPageKit.RenderAsync<GymPage>(h, climber, $"gyms/{gymId}", at)).Html;
        var own = (await GymPageKit.RenderAsync<GymPage>(h, owner, $"gyms/{gymId}", at)).Html;

        Assert.Contains("mailto:info@blocwerk.app?subject=This%20is%20my%20gym%3A%20Block%20%26%20Co", seen, StringComparison.Ordinal);
        Assert.DoesNotContain("Is this your gym?", own, StringComparison.Ordinal);
    }

    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Db", "Postgres")]
    public async Task ABar_WaitsForAChangeOfRolesUnderWay_AndDecidesAfterIt(bool barredGetsARole)
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        var ben = await GymKit.AccountAsync(h, "ben");
        var comment = new BoulderComment { BoulderId = w.BoulderId, UserId = ben.Id, Text = "Nice" };
        await using (var db = h.CreateContext())
        {
            db.BoulderComments.Add(comment);
            await db.SaveChangesAsync();
        }

        // A change of roles in the middle: it holds the gym as every such change does, and nobody else sees it yet.
        await using var change = h.CreateContext();
        await using var underWay = await change.Database.BeginTransactionAsync();
        await GymRoleLock.TakeAsync(change, [w.GymId]);
        if (barredGetsARole)
        {
            change.GymMembers.Add(new GymMember { GymId = w.GymId, UserId = ben.Id, Role = GymRole.Moderator });
            await change.SaveChangesAsync();
        }
        else
        {
            await change.GymMembers.IgnoreQueryFilters().Where(m => m.GymId == w.GymId && m.UserId == w.Owner.Id).ExecuteDeleteAsync();
        }

        var bar = PostgresMembershipTests.Capture(GymBarTests.BarsAs(h, w.Owner).BarAsync(w.GymId, ReportTargetKind.Comment, comment.Id));
        await using (var watcher = h.CreateContext())
        {
            await PostgresMembershipTests.WaitForLockWaitersAsync(watcher, 1, bar);
        }

        await underWay.CommitAsync();

        // Nobody with a role is barred, and nobody bars who just lost theirs.
        Assert.IsType(barredGetsARole ? typeof(UserFacingException) : typeof(UnauthorizedAccessException), await bar);
        await using var after = h.CreateContext();
        Assert.False(await after.GymBars.IgnoreQueryFilters().AnyAsync());
    }
}
