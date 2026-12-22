// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The switch that lets a gym's climbers add boulders and mark any as gone, and what it leaves to the team.</summary>
public sealed class SectionOpenEditingTests
{
    private static readonly SectionBoulderInput Red6A = new("6A", "red");

    [Fact]
    public async Task OnlyAnAdminOfTheGym_TurnsItOnAndOff_AndTheLogKeepsBoth()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (climber, root) = (await GymKit.AccountAsync(h, "climber"), await GymKit.AccountAsync(h, "root", appAdmin: true));
        var (_, elsewhere) = await GymKit.GymAsync(h, "Another gym");
        foreach (var who in new[] { climber, w.Moderator, elsewhere, root, null })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who).SetClimbersAddBouldersAsync(w.GymId, true));
        }

        var service = GymKit.ServiceAs(h, w.Owner);
        Assert.False((await service.GetAsync(w.GymId))!.ClimbersAddBoulders);
        await service.SetClimbersAddBouldersAsync(w.GymId, true);
        await service.SetClimbersAddBouldersAsync(w.GymId, true);
        Assert.True((await service.GetAsync(w.GymId))!.ClimbersAddBoulders);
        await service.SetClimbersAddBouldersAsync(w.GymId, false);

        Assert.False((await service.GetAsync(w.GymId))!.ClimbersAddBoulders);
        Assert.Equal(
            [(GymLogType.ClimbersMayAdd, w.Owner.Id), (GymLogType.ClimbersMayNotAdd, w.Owner.Id)],
            (await LogAsync(h, w.GymId)).Where(e => e.Type is GymLogType.ClimbersMayAdd or GymLogType.ClimbersMayNotAdd).Select(e => (e.Type, e.ActorId)));
    }

    [Fact]
    public async Task WithTheSwitchOff_AClimberChangesNothing_AlsoAfterItWasOn()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = As(h, await GymKit.AccountAsync(h, "climber"));
        Assert.False((await service.GetAsync(w.BoulderId))!.MayArchive);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ArchiveAsync(w.BoulderId));

        await SwitchAsync(h, w, true);
        var own = await service.AddAsync(w.SectionId, Red6A);
        await SwitchAsync(h, w, false);

        Assert.False((await service.GetAsync(own.Id))!.MayArchive);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ArchiveAsync(own.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ArchiveAsync(w.BoulderId));
        Assert.Equal(2, (await service.ListAsync(w.SectionId))!.Boulders.Count);
    }

    [Fact]
    public async Task WithTheSwitchOn_AClimberMarksAnybodysBoulderAsGone_AndChangesNothingElseOfIt()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SwitchAsync(h, w, true);
        var climber = await GymKit.AccountAsync(h, "climber");
        var service = As(h, climber);

        var before = (await service.GetAsync(w.BoulderId))!;
        Assert.Equal((false, true, false), (before.MayEdit, before.MayArchive, before.MayBringBack));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.EditAsync(w.BoulderId, Red6A));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ResetAsync(w.SectionId));
        await service.ArchiveAsync(w.BoulderId);
        await service.ArchiveAsync(w.BoulderId);

        var after = (await service.GetAsync(w.BoulderId))!;
        Assert.Equal((true, false, false, 0), (after.Boulder.IsArchived, after.MayArchive, after.MayBringBack, after.GoneBySamePerson));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.BringBackAsync(w.BoulderId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.BringBackAllAsync(w.BoulderId));
        var entry = Assert.Single(await LogAsync(h, w.GymId), e => e.Type == GymLogType.BoulderArchived);
        Assert.Equal((climber.Id, $"boulder {w.BoulderId}"), (entry.ActorId, entry.Details));
    }

    [Fact]
    public async Task ABarredClimber_ASuspendedOne_AndOneWithoutTheRules_MarkNothingAsGone()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SwitchAsync(h, w, true);
        var barred = await GymKit.AccountAsync(h, "barred");
        var newcomer = await GymKit.AccountAsync(h, "newcomer");
        await BarAsync(h, w, barred);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == newcomer.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.TermsAcceptedAt, (DateTimeOffset?)null));
        }

        Assert.False((await As(h, barred).GetAsync(w.BoulderId))!.MayArchive);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => As(h, barred).ArchiveAsync(w.BoulderId));
        await Assert.ThrowsAsync<TermsNotAcceptedException>(() => As(h, newcomer).ArchiveAsync(w.BoulderId));
        var suspended = await GymKit.AccountAsync(h, "suspended", suspended: true);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => As(h, suspended).ArchiveAsync(w.BoulderId));

        Assert.False((await As(h, w.Moderator).GetAsync(w.BoulderId))!.Boulder.IsArchived);
        Assert.DoesNotContain(await LogAsync(h, w.GymId), e => e.Type == GymLogType.BoulderArchived);
    }

    [Fact]
    public async Task ABoulderMarkedAsGone_KeepsItsLogsVotesCommentsAndClips_AndHasThemWhenItComesBack()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SwitchAsync(h, w, true);
        var fan = await GymKit.AccountAsync(h, "fan");
        var kit = new ClimberKit(h, fan);
        await kit.Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await kit.Comments.AddCommentAsync(w.BoulderId, "Nice one");
        await kit.Feedback.SetRatingAsync(w.BoulderId, 4);
        await kit.AddVideoAsync(w.BoulderId);
        await using (var db = h.CreateContext())
        {
            db.GradeVotes.Add(new GradeVote { BoulderId = w.BoulderId, UserId = fan.Id, Grade = "6B", Against = "6A" });
            await db.SaveChangesAsync();
        }

        await As(h, await GymKit.AccountAsync(h, "climber")).ArchiveAsync(w.BoulderId);
        Assert.Equal((1, 1, 1, 1), await ClimberKit.CountAsync(h, w.BoulderId));
        Assert.Equal(1, (await kit.Comments.GetCommentsAsync(w.BoulderId)).TotalCount);

        await As(h, w.Moderator).BringBackAllAsync(w.BoulderId);
        Assert.Equal((1, 1, 1, 1), await ClimberKit.CountAsync(h, w.BoulderId));
        await using var after = h.CreateContext();
        Assert.False((await after.GradeVotes.IgnoreQueryFilters().SingleAsync(v => v.BoulderId == w.BoulderId)).Settled);
        Assert.Contains((await As(h, fan).ListAsync(w.SectionId))!.Boulders, b => b.Id == w.BoulderId);
    }

    [Fact]
    public async Task AClimberMarksOnlySoManyAsGoneADay_AndBringingBackMakesNoRoom_ButTheTeamGoesOn()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SwitchAsync(h, w, true);
        var climber = await GymKit.AccountAsync(h, "climber");
        await using (var db = h.CreateContext())
        {
            // In another gym, and one of them more than a day ago.
            var now = DateTimeOffset.UtcNow;
            foreach (var who in new[] { climber.Id, w.Moderator.Id })
            {
                db.GymLog.AddRange(Enumerable.Range(0, SectionLimits.Archived).Select(i => new GymLogEntry
                {
                    GymId = Guid.NewGuid(), ActorId = who, Type = GymLogType.BoulderArchived, Details = "boulder x", Timestamp = now.AddHours(i == 0 ? -25 : -1),
                }));
            }

            await db.SaveChangesAsync();
        }

        var next = await SectionKit.BoulderAsync(h, w);
        await As(h, climber).ArchiveAsync(w.BoulderId);
        await As(h, w.Moderator).BringBackAsync(w.BoulderId);

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => As(h, climber).ArchiveAsync(next));
        Assert.Equal(SectionLimits.Message, refusal.Message);
        Assert.False((await As(h, climber).GetAsync(next))!.Boulder.IsArchived);
        await As(h, w.Moderator).ArchiveAsync(next);
        await As(h, w.Moderator).ArchiveAsync(w.BoulderId);
    }

    internal static SectionBoulderService As(WallTestHarness h, User who) => SectionBoulderServiceTests.BouldersAs(h, who);

    internal static Task SwitchAsync(WallTestHarness h, SectionWorld w, bool on) =>
        GymKit.ServiceAs(h, w.Owner).SetClimbersAddBouldersAsync(w.GymId, on);

    internal static async Task BarAsync(WallTestHarness h, SectionWorld w, User who)
    {
        await using var db = h.CreateContext();
        db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = who.Id, BarredById = w.Owner.Id });
        await db.SaveChangesAsync();
    }

    internal static async Task<List<GymLogEntry>> LogAsync(WallTestHarness h, Guid gymId)
    {
        await using var db = h.CreateContext();
        return await db.GymLog.AsNoTracking().Where(e => e.GymId == gymId).OrderBy(e => e.Timestamp).ToListAsync();
    }
}
