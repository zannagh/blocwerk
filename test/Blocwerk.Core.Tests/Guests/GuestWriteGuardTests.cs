// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Projects;
using Blocwerk.Core.Visits;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Guests;

/// <summary>
/// The data-layer guard, through the services the web's pages call: a guest changes nothing on the wall, their own
/// ticks included, keeps what is theirs, and is a full member again once the role is lifted.
/// </summary>
public sealed class GuestWriteGuardTests
{
    [Fact]
    public async Task AGuest_WritesNothingOnTheWall()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        h.ActingUser = s.Guest;
        var projects = new BoulderProjectService(
            h.DbContextFactory, h.CurrentUser, Substitute.For<Blocwerk.Core.Abstractions.IKioskContext>(), h.FeedbackService, NullLogger<BoulderProjectService>.Instance);

        await Refused(() => h.AttemptService.LogAttemptAsync(s.BoulderId, AttemptType.Send));
        await Refused(() => h.SessionService.StartSessionAsync(h.WallId));
        await Refused(() => h.FeedbackService.SetRatingAsync(s.BoulderId, 4));
        await Refused(() => h.FeedbackService.SetFavoriteAsync(s.BoulderId, true));
        await Refused(() => projects.SetProjectAsync(s.BoulderId, true));
        await Refused(() => h.BoulderService.ProposeGradeAsync(s.BoulderId, "7A"));
        await Refused(() => h.BoulderService.CreateBoulderAsync(h.WallId, "Mine", "6A", [], isDraft: true));
        await Refused(() => h.WallService.GetOrCreateJoinTokenAsync(h.WallId));
        await Refused(() => h.BetaVideoService.EnsureCanUploadAsync(s.BoulderId));
        await Refused(() => VisitFixture.Service(h, new VisitTestClock(VisitFixture.Start)).CreateAsync(h.WallId));
        Assert.False(await h.WallService.IsMemberAsync(h.WallId));

        await using var db = h.CreateContext();
        Assert.False(await db.Attempts.AnyAsync());
        Assert.False(await db.ClimbingSessions.AnyAsync());
    }

    [Fact]
    public async Task TheSessionsUser_IsGuarded_EvenWhereNoServiceStampedTheContext()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        await using var db = h.CreateContext();
        db.CurrentUserId = Guid.Empty;
        db.ActingUser = new ActingUser { Id = s.Guest.Id };

        db.Attempts.Add(new Attempt { BoulderId = s.BoulderId, UserId = s.Guest.Id, Type = AttemptType.Flash });

        await Assert.ThrowsAsync<GuestReadOnlyException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task AGuest_ReadsTheWall_KeepsTheirOwnTraining_AndMayLeave()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        h.ActingUser = s.Guest;

        Assert.NotEmpty(await h.WallService.GetMembersAsync(h.WallId));
        Assert.NotEmpty(await h.BoulderService.GetBouldersForWallAsync(h.WallId));
        await using (var db = h.CreateContext())
        {
            db.CurrentUserId = s.Guest.Id;
            db.HangboardSessions.Add(new HangboardSession { UserId = s.Guest.Id });
            await db.SaveChangesAsync();
        }

        await WallMembershipServiceTests.Service(h).LeaveAsync(h.WallId, deleteBetaVideos: true);

        await using var after = h.CreateContext();
        Assert.False(await after.WallMembers.AnyAsync(m => m.UserId == s.Guest.Id));
    }

    [Fact]
    public async Task AGuestOfOneWall_StillClimbsOnAnother_AndOnceLiftedOnThisOne()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        var other = await VisitFixture.SeedOtherWallAsync(h);
        var elsewhere = await VisitFixture.SeedBoulderAsync(h, other);
        await using (var db = h.CreateContext())
        {
            db.WallMembers.Add(new WallMember { WallId = other, UserId = s.Guest.Id, Role = WallRole.Member });
            await db.SaveChangesAsync();
        }

        h.ActingUser = s.Guest;
        await h.AttemptService.LogAttemptAsync(elsewhere, AttemptType.Send);

        h.ActingUser = h.Owner;
        await h.WallService.SetMemberRoleAsync(h.WallId, s.Guest.Id, WallRole.Member);
        h.ActingUser = s.Guest;
        await h.AttemptService.LogAttemptAsync(s.BoulderId, AttemptType.Send);
    }

    [Fact]
    public async Task AGuests3DViewLinkStaysGood_TheirVisitorLinkDoesNot()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        await using var db = h.CreateContext();
        foreach (var scope in new[] { WallVisitScope.Wall, WallVisitScope.View3D })
        {
            db.WallVisitLinks.Add(new WallVisitLink
            {
                WallId = h.WallId, CreatedByUserId = s.Guest.Id, TokenHash = scope.ToString(), Scope = scope,
            });
        }

        await db.SaveChangesAsync();

        var good = await db.WallVisitLinks.Where(VisitLinkCreators.StillMayInvite(db)).Select(l => l.Scope).ToListAsync();

        Assert.Equal([WallVisitScope.View3D], good);
    }

    private static Task Refused(Func<Task> write) => Assert.ThrowsAsync<GuestReadOnlyException>(write);
}
