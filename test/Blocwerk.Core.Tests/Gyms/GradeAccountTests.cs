// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Activities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// What a person logged by grade without a gym (climbs, a session in no place, a session added afterwards) when their
/// account is erased or merged into another, and when its activity is deleted.
/// </summary>
public sealed class GradeAccountTests
{
    [Fact]
    public async Task ClimbsWithoutAGymAndSessionsWithoutAPlace_GoWithAnErasedAccount_AndMoveWithAMergedOne()
    {
        using var h = new WallTestHarness();
        var (leaver, source, target) = (await GymKit.AccountAsync(h, "leaver"), await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        await LogADayAsync(h, leaver);
        var (past, climb, live) = await LogADayAsync(h, source);

        await using (var db = h.CreateContext())
        {
            h.ActingUser = await db.Users.SingleAsync(u => u.Id == leaver.Id);
        }

        Assert.True(await DeletionFixture.CreateService(h, h.BetaStorage).DeleteAsync(leaver.Id));
        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

        await using var after = h.CreateContext();
        var ascent = await after.GymAscents.SingleAsync();
        Assert.Equal((climb.Id, target.Id, true, (Guid?)null), (ascent.Id, ascent.UserId, ascent.WithoutGym, ascent.GymId));
        var sessions = await after.ClimbingSessions.ToListAsync();
        Assert.Equal(new[] { past.Id, live.Id }.Order(), sessions.Select(s => s.Id).Order());
        Assert.All(sessions, s => Assert.Equal((target.Id, (Guid?)null, (Guid?)null), (s.UserId, s.WallId, s.GymId)));
        Assert.Equal(target.Id, (await after.Activities.SingleAsync()).UserId);
        Assert.Equal(climb.Id, Assert.Single((await GymKit.AscentsAs(h, target).ListWithoutGymAsync(0, 20)).Ascents).Id);
    }

    [Fact]
    public async Task DeletingTheActivityOfAPastSession_DeletesTheSessionAndItsClimbs()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (doomed, _, live) = await LogADayAsync(h, sam);
        var kept = await GymKit.SessionsAs(h, sam).AddPastSessionAsync(null, DateTimeOffset.UtcNow.AddDays(-3), 60);
        var keptClimb = await GymKit.AscentsAs(h, sam).LogAsync(null, "6A", AttemptType.Send, sessionId: kept.Id);
        h.ActingUser = sam;

        Assert.True(await new ActivityDeletionService(h.DbContextFactory, h.CurrentUser, NullLogger<ActivityDeletionService>.Instance)
            .DeleteAsync(doomed.ActivityId!.Value));

        await using var db = h.CreateContext();
        Assert.Equal(keptClimb.Id, (await db.GymAscents.SingleAsync()).Id);
        Assert.Equal(new[] { kept.Id, live.Id }.Order(), (await db.ClimbingSessions.ToListAsync()).Select(s => s.Id).Order());
        Assert.Equal(kept.ActivityId, (await db.Activities.SingleAsync()).Id);
    }

    // A session added for yesterday with one climb in it, and a live session in no place.
    private static async Task<(ClimbingSession Past, GymAscent Climb, ClimbingSession Live)> LogADayAsync(WallTestHarness h, User who)
    {
        var sessions = GymKit.SessionsAs(h, who);
        var past = await sessions.AddPastSessionAsync(null, DateTimeOffset.UtcNow.AddDays(-1), 60);
        var climb = await GymKit.AscentsAs(h, who).LogAsync(null, "6B", AttemptType.Send, sessionId: past.Id);
        return (past, climb, await sessions.StartGradeSessionAsync());
    }
}
