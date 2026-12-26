// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Boulders of a past session: which hung that day, what is stored of the picks, and that it is all or nothing.</summary>
public sealed class PastSessionBoulderTests
{
    [Fact]
    public async Task TheDay_IsTheClimbersOwn_ForWhatWasArchivedAndSetThen()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var (h, first) = (kit.Harness, kit.World.BoulderId);
        var second = await SectionKit.BoulderAsync(h, kit.World);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == kit.Climber.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.TimeZoneId, "Europe/Berlin"));
        }

        // 00:30 on the 9th in Berlin, and 23:30 on the 8th.
        await kit.ChangeAsync(first, b => (b.IsArchived, b.ArchivedAt, b.SetOn) = (true, new DateTimeOffset(2026, 3, 8, 23, 30, 0, TimeSpan.Zero), PastBoulderKit.Day));
        await kit.ChangeAsync(second, b => (b.IsArchived, b.ArchivedAt) = (true, new DateTimeOffset(2026, 3, 8, 22, 30, 0, TimeSpan.Zero)));

        Assert.Equal([first], await kit.OfferedAsync());

        var night = new DateTimeOffset(2026, 3, 9, 0, 30, 0, TimeSpan.FromHours(1));
        await kit.Sessions.AddPastSessionAsync(kit.World.GymId, night, 60, null, [new PastSessionBoulder(first, AttemptType.Send)]);

        Assert.Equal(night, Assert.Single(await kit.LogsAsync()).Timestamp);
        var offered = await SectionBoulderServiceTests.BouldersAs(h, kit.Climber).OnDayAsync(kit.World.GymId, PastBoulderKit.Day);
        var boulder = Assert.Single(Assert.Single(offered.Sections).Boulders);
        Assert.Equal((true, "Send"), (boulder.IsGone, boulder.LoggedThatDay));
    }

    [Theory]
    [InlineData("set later")]
    [InlineData("taken down")]
    [InlineData("draft")]
    [InlineData("archived before")]
    [InlineData("archived, no time")]
    [InlineData("section closed")]
    public async Task WhatDidNotHangThatDay_IsNotOffered_AndRefused(string how)
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var id = kit.World.BoulderId;
        Assert.Equal([id], await kit.OfferedAsync());
        await kit.ChangeAsync(id, b =>
        {
            b.SetOn = how == "set later" ? PastBoulderKit.Day.AddDays(1) : null;
            b.TakenDown = how == "taken down" ? BoulderTakeDown.ByGym : null;
            b.IsDraft = how == "draft";
            b.IsArchived = how.StartsWith("archived");
            b.ArchivedAt = how == "archived before" ? PastBoulderKit.Start.AddDays(-2).ToUniversalTime() : null;
        });
        if (how == "section closed")
        {
            await SectionKit.SectionsAs(kit.Harness, kit.World.Moderator).SetArchivedAsync(kit.World.SectionId, true);
        }

        // For the people who run the gym too.
        Assert.Empty(await kit.OfferedAsync());
        Assert.Empty(await kit.OfferedAsync(kit.World.Owner));
        var refused = await Assert.ThrowsAsync<UserFacingException>(() => kit.AddAsync(null, (id, AttemptType.Send)));
        Assert.Equal(SessionService.BoulderNotThereMessage, refused.Message);
        Assert.Equal(0, await kit.SessionCountAsync());
    }

    [Theory]
    [InlineData(AttemptType.Attempt, AttemptType.Flash, true)]
    [InlineData(AttemptType.Attempt, AttemptType.Send, true)]
    [InlineData(AttemptType.Attempt, AttemptType.Attempt, false)]
    [InlineData(AttemptType.Send, AttemptType.Flash, false)]
    [InlineData(AttemptType.Flash, AttemptType.Attempt, false)]
    public async Task WhatWasLoggedThatDay_IsNotCountedTwice(AttemptType before, AttemptType pick, bool stored)
    {
        using var kit = await PastBoulderKit.CreateAsync();
        await kit.LoggedBeforeAsync(kit.World.BoulderId, kit.Climber, before);

        await kit.AddAsync(null, (kit.World.BoulderId, pick));

        Assert.Equal(stored ? 2 : 1, (await kit.LogsAsync()).Count);
        Assert.Equal(1, await kit.SessionCountAsync());
    }

    [Fact]
    public async Task AnotherPersonsLog_NeitherShowsNorBlocks()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        await kit.LoggedBeforeAsync(kit.World.BoulderId, kit.World.Owner, AttemptType.Flash);

        var offered = await SectionBoulderServiceTests.BouldersAs(kit.Harness, kit.Climber).OnDayAsync(kit.World.GymId, PastBoulderKit.Day);
        await kit.AddAsync(null, (kit.World.BoulderId, AttemptType.Flash));

        Assert.Null(offered.Sections[0].Boulders[0].LoggedThatDay);
        Assert.Single(await kit.LogsAsync());
    }

    [Fact]
    public async Task BouldersOfTwoSections_AreLoggedAtTheStart_OnceAlsoWhenSentAgain()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var (first, second, key) = (kit.World.BoulderId, await BoulderInASecondSectionAsync(kit), Guid.NewGuid());

        var session = await kit.AddAsync(key, (first, AttemptType.Flash), (second, AttemptType.Attempt));
        await kit.ChangeAsync(second, b => b.TakenDown = BoulderTakeDown.ByGym);
        var again = await kit.AddAsync(key, (first, AttemptType.Flash), (second, AttemptType.Attempt));

        Assert.Equal(session.Id, again.Id);
        Assert.Equal(1, await kit.SessionCountAsync());
        var logs = await kit.LogsAsync();
        Assert.Equal(new[] { first, second }.Order(), logs.Select(a => a.BoulderId).Order());
        Assert.All(logs, a => Assert.Equal((session.StartedAt, false, session.ActivityId), (a.Timestamp, a.TimeIsWallClock!.Value, a.ActivityId)));
        await using var db = kit.Harness.CreateContext();
        Assert.Equal(2, await db.ActivityLog.IgnoreQueryFilters().CountAsync(e => e.UserId == kit.Climber.Id && e.AttemptId != null));
    }

    [Fact]
    public async Task AFailureInTheSecondSection_LeavesNeitherSessionNorLogs()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var second = await BoulderInASecondSectionAsync(kit);
        var factory = kit.Harness.DbContextFactory;
        factory.Interceptors = [.. factory.Interceptors, new FailingLog(second)];

        await Assert.ThrowsAsync<DbUpdateException>(
            () => kit.AddAsync(Guid.NewGuid(), (kit.World.BoulderId, AttemptType.Send), (second, AttemptType.Send)));

        Assert.Empty(await kit.LogsAsync());
        Assert.Equal(0, await kit.SessionCountAsync());
    }

    [Fact]
    public async Task SomebodyBarred_GetsNotNow_AndNothingIsStored()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        await using (var db = kit.Harness.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = kit.World.GymId, UserId = kit.Climber.Id, BarredById = kit.World.Owner.Id });
            await db.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => kit.AddAsync(null, (kit.World.BoulderId, AttemptType.Send)));

        Assert.Equal(GymClimberAccess.NotNow, refused.Message);
        Assert.Equal(0, await kit.SessionCountAsync());
    }

    [Fact]
    public async Task WhatCannotBeAsked_IsRefusedBeforeAnythingIsStored()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var one = new PastSessionBoulder(kit.World.BoulderId, AttemptType.Send);
        var many = Enumerable.Range(0, 101).Select(_ => new PastSessionBoulder(Guid.NewGuid(), AttemptType.Send)).ToList();
        async Task RefusedAsync(Guid? gymId, string message, params PastSessionBoulder[] picks) => Assert.Equal(
            message,
            (await Assert.ThrowsAsync<UserFacingException>(() => kit.Sessions.AddPastSessionAsync(gymId, PastBoulderKit.Start, 90, null, picks))).Message);

        await RefusedAsync(null, SessionService.BouldersNeedGymMessage, one);
        await RefusedAsync(kit.World.GymId, SessionService.BoulderTwiceMessage, one, one);
        await RefusedAsync(kit.World.GymId, SessionService.TooManyBouldersMessage, [.. many]);
        await RefusedAsync(kit.World.GymId, SessionService.BoulderResultMessage, one with { Type = (AttemptType)7 });

        Assert.Equal(0, await kit.SessionCountAsync());
    }

    private static async Task<Guid> BoulderInASecondSectionAsync(PastBoulderKit kit)
    {
        var section = await SectionKit.SectionsAs(kit.Harness, kit.World.Moderator).AddAsync(kit.World.GymId, "Slab");
        return await SectionKit.BoulderAsync(kit.Harness, kit.World with { SectionId = section.Id });
    }

    private sealed class FailingLog(Guid boulderId) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            eventData.Context!.ChangeTracker.Entries<Attempt>().Any(e => e.State == EntityState.Added && e.Entity.BoulderId == boulderId)
                ? throw new DbUpdateException("The log was not saved.")
                : ValueTask.FromResult(result);
    }
}
