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

/// <summary>The boulders of a gym's sections: who reads, adds, changes and archives them, and what is stored.</summary>
public sealed class SectionBoulderServiceTests
{
    private static readonly SectionBoulderInput Red6A = new("6A", "red");

    [Fact]
    public async Task AddedByAModerator_ItStandsInTheList_NamedByItsColour()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = BouldersAs(h, w.Moderator);
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3);

        var older = await service.AddAsync(w.SectionId, new SectionBoulderInput("V3", SectionColors.Several, " Dach ", day.AddDays(-1), " no arete "));
        var plain = await service.AddAsync(w.SectionId, Red6A with { SetOn = day });

        Assert.Equal(("Dach", "6A+", "several", day.AddDays(-1), "no arete"), (older.Name, older.Grade, older.HoldColor, older.SetOn!.Value, older.Rule));
        Assert.Equal(("Red", "6A"), (plain.Name, plain.Grade));
        var list = (await BouldersAs(h, await GymKit.AccountAsync(h, "climber")).ListAsync(w.SectionId))!;
        Assert.Equal((w.GymId, "Cave", false, false), (list.GymId, list.Name, list.IsArchived, list.MayAdd));
        // The one without a day comes last, though it was added today.
        Assert.Equal([plain.Id, older.Id, w.BoulderId], list.Boulders.Select(b => b.Id));
        Assert.True((await service.ListAsync(w.SectionId))!.MayAdd);
    }

    [Fact]
    public async Task WhatIsEntered_IsChecked()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = BouldersAs(h, w.Moderator);
        async Task RefusedAsync(SectionBoulderInput input, string message) =>
            Assert.Equal(message, (await Assert.ThrowsAsync<UserFacingException>(() => service.AddAsync(w.SectionId, input))).Message);

        await RefusedAsync(Red6A with { Grade = "11" }, SectionBoulderService.GradeMessage);
        await RefusedAsync(Red6A with { HoldColor = "beige" }, SectionBoulderService.ColorMessage);
        await RefusedAsync(Red6A with { Name = new string('a', SectionBoulderService.NameMaxLength + 1) }, SectionBoulderService.NameMessage);
        await RefusedAsync(Red6A with { Grade = null }, SectionBoulderService.GradeMessage);
        await RefusedAsync(Red6A with { Rule = new string('a', Boulder.CustomRuleMaxLength + 1) }, SectionBoulderService.RuleMessage);
        await RefusedAsync(Red6A with { SetOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2) }, SectionBoulderService.SetOnMessage);

        Assert.Equal([w.BoulderId], (await service.ListAsync(w.SectionId))!.Boulders.Select(b => b.Id));
    }

    [Fact]
    public async Task OnlyTheGymsPeople_AddChangeArchiveAndReset()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (_, otherOwner) = await GymKit.GymAsync(h, "Another gym");
        foreach (var who in new[] { await GymKit.AccountAsync(h, "climber"), otherOwner })
        {
            await RefusedAllAsync(BouldersAs(h, who), w);
        }

        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        await Assert.ThrowsAsync<KioskRestrictedException>(() => BouldersAs(h, w.Owner, kiosk).ListAsync(w.SectionId));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => BouldersAs(h, w.Owner, kiosk).AddAsync(w.SectionId, Red6A));
        Assert.Equal([w.BoulderId], (await BouldersAs(h, w.Owner).ListAsync(w.SectionId))!.Boulders.Select(b => b.Id));
    }

    [Fact]
    public async Task AWallAndItsBoulders_AreNoSection()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = new Boulder { WallId = h.WallId, Name = "On the wall", CreatedByUserId = h.Owner.Id };
        await using (var db = h.CreateContext())
        {
            db.Boulders.Add(boulder);
            await db.SaveChangesAsync();
        }

        var service = BouldersAs(h, h.Owner);
        Assert.Null(await service.ListAsync(h.WallId));
        Assert.Null(await service.GetAsync(boulder.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.AddAsync(h.WallId, Red6A));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.EditAsync(boulder.Id, Red6A));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ResetAsync(h.WallId));
    }

    [Fact]
    public async Task WhereTheGymLetsClimbersAdd_TheyChangeTheirOwn_ButNotItsGrade_NorBringItBack()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await using (var db = h.CreateContext())
        {
            await db.Gyms.Where(g => g.Id == w.GymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.ClimbersAddBoulders, true));
        }

        var service = BouldersAs(h, climber);
        var own = await service.AddAsync(w.SectionId, Red6A);
        Assert.Equal("Blue", (await service.EditAsync(own.Id, new SectionBoulderInput("6A", "blue"))).Name);
        Assert.Equal(
            SectionBoulderService.GradeIsTheGymsMessage,
            (await Assert.ThrowsAsync<UserFacingException>(() => service.EditAsync(own.Id, new SectionBoulderInput("6B", "blue")))).Message);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.EditAsync(w.BoulderId, Red6A));

        // "V2" is 5+ and 6A: read from the 6A, it is no other grade.
        Assert.Equal("6A", (await service.EditAsync(own.Id, new SectionBoulderInput("V2", "blue"))).Grade);

        await service.ArchiveAsync(own.Id);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.EditAsync(own.Id, new SectionBoulderInput(null, "red")));
        Assert.False((await service.GetAsync(own.Id))!.MayEdit);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.BringBackAsync(own.Id));
        Assert.True((await BouldersAs(h, w.Moderator).GetAsync(own.Id))!.MayBringBack);
        await BouldersAs(h, w.Moderator).BringBackAsync(own.Id);
        Assert.Contains((await service.ListAsync(w.SectionId))!.Boulders, b => b.Id == own.Id && b.Grade == "6A");

        for (var i = 1; i < SectionLimits.Boulders; i++)
        {
            await service.AddAsync(w.SectionId, Red6A);
        }

        Assert.Equal(SectionLimits.Message, (await Assert.ThrowsAsync<UserFacingException>(() => service.AddAsync(w.SectionId, Red6A))).Message);
    }

    [Fact]
    public async Task AHiddenGym_AndABar_CloseIt_AndAnArchivedSectionIsOnlyRead()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (climber, barred) = (await GymKit.AccountAsync(h, "climber"), await GymKit.AccountAsync(h, "barred"));
        await using (var db = h.CreateContext())
        {
            await db.Gyms.Where(g => g.Id == w.GymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.ClimbersAddBoulders, true));
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = barred.Id, BarredById = w.Owner.Id });
            await db.SaveChangesAsync();
        }

        Assert.False((await BouldersAs(h, barred).ListAsync(w.SectionId))!.MayAdd);
        Assert.False((await BouldersAs(h, barred).GetAsync(w.BoulderId))!.MayTakePart);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => BouldersAs(h, barred).AddAsync(w.SectionId, Red6A));

        await SectionKit.SectionsAs(h, w.Moderator).SetArchivedAsync(w.SectionId, true);
        var closed = (await BouldersAs(h, w.Moderator).ListAsync(w.SectionId))!;
        Assert.Equal((true, false, 1), (closed.IsArchived, closed.MayAdd, closed.Boulders.Count));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => BouldersAs(h, w.Moderator).AddAsync(w.SectionId, Red6A));

        await GymKit.HideAsync(h, w.GymId);
        Assert.Null(await BouldersAs(h, climber).ListAsync(w.SectionId));
        Assert.Null(await BouldersAs(h, climber).GetAsync(w.BoulderId));
        Assert.Empty(await BouldersAs(h, climber).SimilarAsync(w.SectionId, "6A", "red"));
        Assert.NotNull(await BouldersAs(h, w.Moderator).ListAsync(w.SectionId));
    }

    [Fact]
    public async Task WhoAddedIt_IsNamedOnlyWhenTheyShareInGyms()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var reader = await GymKit.AccountAsync(h, "reader");
        var service = BouldersAs(h, reader);

        var hidden = (await service.GetAsync(w.BoulderId))!;
        Assert.Equal((null, false, false, true), (hidden.AddedBy, hidden.AddedByReader, hidden.MayEdit, hidden.MayTakePart));
        var own = (await BouldersAs(h, w.Moderator).GetAsync(w.BoulderId))!;
        Assert.Equal((null, true, true), (own.AddedBy, own.AddedByReader, own.MayEdit));

        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == w.Moderator.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoInGyms, true));
        }

        Assert.Equal("moderator", (await service.GetAsync(w.BoulderId))!.AddedBy);
        await using (var db = h.CreateContext())
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = w.Moderator.Id, BlockedId = reader.Id });
            await db.SaveChangesAsync();
        }

        Assert.Null((await service.GetAsync(w.BoulderId))!.AddedBy);
    }

    [Fact]
    public async Task SimilarOnes_HaveTheColour_AndAtMostAGradeBetween()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = BouldersAs(h, w.Moderator);
        var near = new List<Guid>();
        foreach (var grade in new[] { "5+", "6A", "6A+" })
        {
            near.Add((await service.AddAsync(w.SectionId, Red6A with { Grade = grade })).Id);
        }

        var harder = (await service.AddAsync(w.SectionId, Red6A with { Grade = "6B" })).Id;
        var easier = (await service.AddAsync(w.SectionId, Red6A with { Grade = "5" })).Id;
        await service.AddAsync(w.SectionId, Red6A with { HoldColor = "blue" });
        var gone = await service.AddAsync(w.SectionId, Red6A);
        await service.ArchiveAsync(gone.Id);

        Assert.Equal(near.Order(), (await service.SimilarAsync(w.SectionId, "6A", "red")).Select(b => b.Id).Order());

        // Around both grades "V2" stands for.
        var both = (await service.SimilarAsync(w.SectionId, "V2", "red")).Select(b => b.Id).ToList();
        Assert.Equal(near.Append(easier).Order(), both.Order());
        Assert.DoesNotContain(harder, both);
        Assert.Empty(await service.SimilarAsync(w.SectionId, "nonsense", "red"));
    }

    [Fact]
    public async Task AnotherGrade_SettlesTheVotesOnIt()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var service = BouldersAs(h, w.Moderator);
        var boulder = await service.AddAsync(w.SectionId, Red6A);
        await using (var db = h.CreateContext())
        {
            db.GradeVotes.Add(new GradeVote { BoulderId = boulder.Id, UserId = climber.Id, Grade = "6B", Against = "6A" });
            await db.SaveChangesAsync();
        }

        foreach (var untouched in new[] { "6A", "V2", null })
        {
            Assert.Equal("6A", (await service.EditAsync(boulder.Id, Red6A with { Name = "Dach", Grade = untouched })).Grade);
            Assert.False(await SettledAsync(h));
        }

        Assert.Equal("6A+", (await service.EditAsync(boulder.Id, Red6A with { Name = "Dach", Grade = "6A+" })).Grade);
        Assert.True(await SettledAsync(h));
    }

    [Fact]
    public async Task AReset_ArchivesThemAll_KeepsWhatPeopleLeft_AndIsInTheGymsLog()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = new ClimberKit(h, await GymKit.AccountAsync(h, "climber"));
        await climber.Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await climber.Comments.AddCommentAsync(w.BoulderId, "Nice one");
        var service = BouldersAs(h, w.Moderator);
        await service.AddAsync(w.SectionId, Red6A);
        var next = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Slab");
        var elsewhere = await service.AddAsync(next.Id, Red6A);

        Assert.Equal(2, await service.ResetAsync(w.SectionId));
        Assert.Equal(0, await service.ResetAsync(w.SectionId));

        Assert.Empty((await service.ListAsync(w.SectionId))!.Boulders);
        Assert.Equal(2, (await service.ListAsync(w.SectionId, archived: true))!.Boulders.Count);
        Assert.Equal([elsewhere.Id], (await service.ListAsync(next.Id))!.Boulders.Select(b => b.Id));
        var left = await ClimberKit.CountAsync(h, w.BoulderId);
        Assert.Equal((1, 1), (left.Comments, left.Logs));
        await using var db = h.CreateContext();
        var entry = Assert.Single(await db.GymLog.Where(e => e.Type == GymLogType.SectionReset).ToListAsync());
        Assert.Equal((w.GymId, w.Moderator.Id, "2 boulders in Cave"), (entry.GymId, entry.ActorId, entry.Details));
    }

    internal static SectionBoulderService BouldersAs(WallTestHarness h, User who, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new SectionBoulderService(h.DbContextFactory, current, NullLogger<SectionBoulderService>.Instance, kiosk);
    }

    private static async Task RefusedAllAsync(SectionBoulderService service, SectionWorld w)
    {
        Assert.False((await service.GetAsync(w.BoulderId))!.MayEdit);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.AddAsync(w.SectionId, Red6A));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.EditAsync(w.BoulderId, Red6A));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ArchiveAsync(w.BoulderId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ResetAsync(w.SectionId));
    }

    private static async Task<bool> SettledAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return (await db.GradeVotes.IgnoreQueryFilters().SingleAsync()).Settled;
    }
}
