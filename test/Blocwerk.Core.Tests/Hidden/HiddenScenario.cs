// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Hidden;

/// <summary>
/// A wall with an ordinary member and a hidden one who left a mark everywhere: a send, a comment, a rating, a grade
/// proposal, a setter credit, a boulder of their own, an activity entry and an open session. Both sent the same boulder.
/// </summary>
internal sealed record HiddenScenario(User Member, User Admin, User Tester, Guid BoulderId, Guid TesterBoulderId)
{
    public const string Login = "Blocwerk-Tester";

    public static async Task<HiddenScenario> SeedAsync(WallTestHarness h)
    {
        h.DbContextFactory.HiddenLogins = [Login.ToLowerInvariant()];
        ((TestRootDbContextFactory)h.RootContextFactory).HiddenLogins = [Login.ToLowerInvariant()];
        await h.SeedWallAsync(holdCount: 1);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var admin = await h.AddMemberAsync("admin@test", WallRole.Admin);
        var tester = await h.AddMemberAsync("tester@test", WallRole.Member);

        // Seeded by a context with no viewer, which hides the tester's rows from reads but not from writes.
        await using var db = h.CreateContext();
        (await db.Users.SingleAsync(u => u.Id == tester.Id)).LoginUsername = Login;
        tester.LoginUsername = Login;
        var own = new Boulder { WallId = h.WallId, Name = "Review", CreatedByUserId = tester.Id };
        db.Boulders.Add(own);
        db.Attempts.AddRange(
            new Attempt { BoulderId = boulder, UserId = tester.Id, Type = AttemptType.Flash },
            new Attempt { BoulderId = boulder, UserId = member.Id, Type = AttemptType.Send });
        db.BoulderComments.Add(new BoulderComment { BoulderId = boulder, UserId = tester.Id, Text = "testing" });
        db.BoulderRatings.AddRange(
            new BoulderRating { BoulderId = boulder, UserId = tester.Id, Stars = 1 },
            new BoulderRating { BoulderId = boulder, UserId = member.Id, Stars = 5 });
        db.GradeProposals.Add(new GradeProposal { BoulderId = boulder, ProposedByUserId = tester.Id, ProposedGrade = "8A" });
        db.BoulderSetters.Add(new BoulderSetter { BoulderId = boulder, UserId = tester.Id });
        db.ActivityLog.AddRange(
            new ActivityLogEntry { WallId = h.WallId, BoulderId = boulder, UserId = tester.Id, Type = ActivityType.AttemptLogged },
            new ActivityLogEntry { WallId = h.WallId, UserId = admin.Id, SubjectUserId = tester.Id, Type = ActivityType.MemberRemoved });
        db.ClimbingSessions.Add(new ClimbingSession { WallId = h.WallId, UserId = tester.Id });
        await db.SaveChangesAsync();
        return new HiddenScenario(member, admin, tester, boulder, own.Id);
    }

    public static BoulderFeedbackService Feedback(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser, NullLogger<BoulderFeedbackService>.Instance);

    public static ProgressionService Progression(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser, h.WallService, NullLogger<ProgressionService>.Instance);
}
