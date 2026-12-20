// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Logging by grade in a gym: what is stored, that a replay stores nothing twice, whose the climbs are, and where they count.</summary>
public sealed class GymAscentTests
{
    [Fact]
    public async Task AClimb_IsStoredAsFont_AndOncePerClientRequestId()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var ((gymId, _), (otherGym, _)) = (await GymKit.GymAsync(h, "A"), await GymKit.GymAsync(h, "B"));
        var key = Guid.NewGuid();

        var first = await GymKit.AscentsAs(h, sam).LogAsync(gymId, " V5 ", AttemptType.Send, clientRequestId: key);
        var again = await GymKit.AscentsAs(h, sam).LogAsync(gymId, "V5", AttemptType.Send, clientRequestId: key);
        var kims = await GymKit.AscentsAs(h, kim).LogAsync(gymId, "6B", AttemptType.Flash, clientRequestId: key);
        await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send);
        await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send);

        Assert.Equal((GradeScale.ToFont("V5"), first.Id), (first.Grade, again.Id));
        Assert.NotEqual(first.Id, kims.Id);
        Assert.NotNull(first.ActivityId);
        await using var db = h.CreateContext();
        Assert.Equal(3, await db.GymAscents.CountAsync(a => a.UserId == sam.Id));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => GymKit.AscentsAs(h, sam).LogAsync(otherGym, "V5", AttemptType.Send, clientRequestId: key));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => GymKit.AscentsAs(h, sam).LogAsync(gymId, "V5", AttemptType.Send, clientRequestId: Guid.Empty));
        await Assert.ThrowsAsync<UserFacingException>(() => GymKit.AscentsAs(h, sam).LogAsync(gymId, "hard", AttemptType.Send));
        await Assert.ThrowsAsync<InvalidOperationException>(() => GymKit.AscentsAs(h, sam).LogAsync(Guid.NewGuid(), "6B", AttemptType.Send));
    }

    [Fact]
    public async Task MyClimbs_AreMine_AnotherPersonNeitherReadsNorDeletesThem()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var (gymId, owner) = await GymKit.GymAsync(h);
        var mine = await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send);

        foreach (var other in new[] { kim, owner })
        {
            Assert.Empty((await GymKit.AscentsAs(h, other).ListMineAsync(gymId, 0, 20)).Ascents);
            Assert.False(await GymKit.AscentsAs(h, other).DeleteMineAsync(gymId, mine.Id));
        }

        Assert.Equal(mine.Id, Assert.Single((await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 20)).Ascents).Id);
        Assert.False(await GymKit.AscentsAs(h, sam).DeleteMineAsync(Guid.NewGuid(), mine.Id));
        Assert.True(await GymKit.AscentsAs(h, sam).DeleteMineAsync(gymId, mine.Id));
        Assert.Empty((await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 20)).Ascents);
    }

    [Fact]
    public async Task MyClimbs_ComeInPages_NewestFirst()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        var noon = new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        foreach (var minute in new[] { 0, 1, 2 })
        {
            await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6A", AttemptType.Attempt, noon.AddMinutes(minute));
        }

        var first = await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 2);
        var last = await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 1, 2);
        var clamped = await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, -3, 500);

        Assert.Equal([noon.AddMinutes(2), noon.AddMinutes(1)], first.Ascents.Select(a => a.LoggedAt));
        Assert.Equal([noon], last.Ascents.Select(a => a.LoggedAt));
        Assert.Equal((1, null), (first.NextPage, last.NextPage));
        Assert.Equal(3, clamped.Ascents.Count);
    }

    [Fact]
    public async Task AHiddenGym_TakesNoClimbAndNoSession_ButWhatWasLoggedStaysReadable()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, owner) = await GymKit.GymAsync(h);
        await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send);
        await GymKit.HideAsync(h, gymId);

        foreach (var who in new[] { sam, owner })
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => GymKit.AscentsAs(h, who).LogAsync(gymId, "6B", AttemptType.Send));
            Assert.Equal(GymService.NotFoundMessage, refused.Message);
        }

        h.ActingUser = sam;
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.SessionService.StartGymSessionAsync(gymId));
        Assert.Single((await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 20)).Ascents);
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.GymAscents.CountAsync());
    }

    [Fact]
    public async Task SendsAndFlashes_CountInTheRating_AndEveryClimbInTheActivity()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        h.ActingUser = sam;
        var progression = new ProgressionService(h.DbContextFactory, h.CurrentUser, h.WallService, NullLogger<ProgressionService>.Instance);
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(0, (await progression.GetProgressionAsync()).BoulderScore);

        var send = await GymKit.AscentsAs(h, sam).LogAsync(gymId, "7A", AttemptType.Send, now);
        await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6A", AttemptType.Flash, now);
        await GymKit.AscentsAs(h, sam).LogAsync(gymId, "8A", AttemptType.Attempt, now);

        var expected = (GradeScoring.GetScore("7A", false) + GradeScoring.GetScore("6A", true)) / 2.0;
        Assert.Equal(expected, (await progression.GetProgressionAsync()).BoulderScore);
        var activity = Assert.Single(await progression.GetActivitiesAsync());
        Assert.Equal((send.ActivityId, 3), (activity.Id, activity.BoulderCount));
        var rows = (await progression.GetActivityAsync(activity.Id))!.Boulders;
        Assert.Equal(["8A", "7A", "6A"], rows.Select(r => r.Grade));
        Assert.Equal(rows, (await progression.GetDaySummaryAsync(DateOnly.FromDateTime(now.UtcDateTime))).Boulders);
        Assert.True((await progression.GetActivityGridAsync()).Single(d => d.Date == DateOnly.FromDateTime(now.UtcDateTime)).Intensity > 0);
    }

    [Fact]
    public async Task AGym_SaysWhenTheReaderAlsoImportsItFromTopLogger()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var ((linked, _), (plain, _)) = (await GymKit.GymAsync(h, "Linked"), await GymKit.GymAsync(h, "Plain"));
        await using (var db = h.CreateContext())
        {
            var external = new ExternalGym { ExternalId = "tl-1", Name = "Linked" };
            db.ExternalGyms.Add(external);
            db.ExternalAscents.Add(new ExternalAscent
            {
                UserId = sam.Id, ExternalId = "tick-1", ClimbName = "Unknown climb", ExternalGymId = external.Id, LoggedAt = DateTimeOffset.UtcNow,
            });
            (await db.Gyms.SingleAsync(g => g.Id == linked)).ExternalGymId = external.Id;
            await db.SaveChangesAsync();
        }

        Assert.True((await GymKit.ServiceAs(h, sam).GetAsync(linked))!.SyncedFromTopLogger);
        Assert.False((await GymKit.ServiceAs(h, kim).GetAsync(linked))!.SyncedFromTopLogger);
        Assert.False((await GymKit.ServiceAs(h, sam).GetAsync(plain))!.SyncedFromTopLogger);
        Assert.Equal([true, false], (await GymKit.ServiceAs(h, sam).ListAsync(0, 20)).Gyms.Select(g => g.SyncedFromTopLogger));
    }
}
