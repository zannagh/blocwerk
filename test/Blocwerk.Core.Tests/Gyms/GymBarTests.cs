// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Who takes part in a gym's sections, and barring somebody from it.</summary>
public sealed class GymBarTests
{
    [Fact]
    public async Task AClimberReadsAndTakesPart_ButNeverManages_AndNotInAHiddenGym()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var suspended = await GymKit.AccountAsync(h, "suspended", suspended: true);

        Assert.Equal((true, true, false), await MayAsync(h, w, climber.Id));
        Assert.Equal((false, false, false), await MayAsync(h, w, suspended.Id));
        Assert.Equal((false, false, false), await MayAsync(h, w, Guid.Empty));
        var erased = await GymKit.AccountAsync(h, "erased");
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == erased.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTimeOffset.UtcNow));
        }

        Assert.Equal((false, false, false), await MayAsync(h, w, erased.Id));

        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == climber.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.TermsAcceptedAt, (DateTimeOffset?)null));
        }

        Assert.Equal((true, false, false), await MayAsync(h, w, climber.Id));
        await GymKit.HideAsync(h, w.GymId);
        Assert.Equal((false, false, false), await MayAsync(h, w, climber.Id));
        Assert.Equal((true, true, true), await MayAsync(h, w, w.Moderator.Id));
    }

    [Fact]
    public async Task AddingBoulders_IsForTheGymsPeople_UntilTheGymOpensIt()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await ClimberWhoWroteAsync(h, w);
        await using var db = h.CreateContext();

        Assert.True(await GymClimberAccess.MayAddBouldersAsync(db, w.GymId, w.Moderator.Id));
        Assert.False(await GymClimberAccess.MayAddBouldersAsync(db, w.GymId, climber.Id));
        await db.Gyms.Where(g => g.Id == w.GymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.ClimbersAddBoulders, true));
        Assert.True(await GymClimberAccess.MayAddBouldersAsync(db, w.GymId, climber.Id));
        await BarAsync(h, w, climber);
        Assert.False(await GymClimberAccess.MayAddBouldersAsync(db, w.GymId, climber.Id));
    }

    [Fact]
    public async Task ABarInAnotherGym_ChangesNothingHere()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var (otherId, otherOwner) = await GymKit.GymAsync(h, "Another gym");
        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = otherId, UserId = climber.Id, BarredById = otherOwner.Id });
            await db.SaveChangesAsync();
        }

        Assert.Equal((true, true, false), await MayAsync(h, w, climber.Id));
    }

    [Fact]
    public async Task ABarStopsTakingPart_NotReading_AndCanBeLifted_AndTheGymsLogHasBoth()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await ClimberWhoWroteAsync(h, w);
        var service = BarsAs(h, w.Owner);

        await BarAsync(h, w, climber);
        await BarAsync(h, w, climber);
        Assert.Equal((true, false, false), await MayAsync(h, w, climber.Id));
        var bar = Assert.Single(await service.ListAsync(w.GymId));
        Assert.Equal((null, ReportTargetKind.Comment), (bar.Name, bar.FromKind));

        await service.LiftAsync(w.GymId, bar.Id);
        await service.LiftAsync(w.GymId, bar.Id);
        Assert.Equal((true, true, false), await MayAsync(h, w, climber.Id));
        await using var db = h.CreateContext();
        Assert.Equal(
            [(GymLogType.Barred, w.Owner.Id, (Guid?)climber.Id), (GymLogType.BarLifted, w.Owner.Id, climber.Id)],
            (await db.GymLog.Where(e => e.SubjectUserId == climber.Id).OrderBy(e => e.Type).ToListAsync()).Select(e => (e.Type, e.ActorId, e.SubjectUserId)));
    }

    [Fact]
    public async Task OnlyAnAdminBars_AndOnlySomebodyWhoWroteThereAndDoesNotRunTheGym()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await ClimberWhoWroteAsync(h, w);
        var comment = await CommentOfAsync(h, climber.Id);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        foreach (var who in new[] { w.Moderator, climber, (await GymKit.GymAsync(h, "Another gym")).Owner })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => BarsAs(h, who).BarAsync(w.GymId, ReportTargetKind.Comment, comment));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => BarsAs(h, who).LiftAsync(w.GymId, Guid.NewGuid()));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => BarsAs(h, who).ListAsync(w.GymId));
        }

        await Assert.ThrowsAsync<KioskRestrictedException>(() => BarsAs(h, w.Owner, kiosk).BarAsync(w.GymId, ReportTargetKind.Comment, comment));
        var service = BarsAs(h, w.Owner);
        foreach (var (kind, target) in new[]
        {
            (ReportTargetKind.Comment, Guid.NewGuid()), (ReportTargetKind.BetaVideo, comment), (ReportTargetKind.Person, climber.Id), (ReportTargetKind.Comment, climber.Id),
        })
        {
            Assert.Equal(GymBarService.NotFoundMessage, (await Assert.ThrowsAsync<InvalidOperationException>(() => service.BarAsync(w.GymId, kind, target))).Message);
        }

        // The moderator added the boulder.
        Assert.Equal(
            GymBarService.NotPossibleMessage,
            (await Assert.ThrowsAsync<UserFacingException>(() => service.BarAsync(w.GymId, ReportTargetKind.Boulder, w.BoulderId))).Message);
        Assert.Empty(await service.ListAsync(w.GymId));
    }

    [Theory]
    [InlineData(ReportTargetKind.Comment)]
    [InlineData(ReportTargetKind.BetaVideo)]
    [InlineData(ReportTargetKind.Boulder)]
    public async Task ABarStartsFromAnythingOthersSee_OfThisGymsSectionsOnly(ReportTargetKind kind)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var (here, onWall) = (await LeaveAsync(h, w.SectionId, climber.Id, kind), await LeaveAsync(h, h.WallId, climber.Id, kind));
        var service = BarsAs(h, w.Owner);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.BarAsync(w.GymId, kind, onWall));
        Assert.True((await MayAsync(h, w, climber.Id)).TakePart);

        await service.BarAsync(w.GymId, kind, here);
        Assert.False((await MayAsync(h, w, climber.Id)).TakePart);
        Assert.Equal(kind, Assert.Single(await service.ListAsync(w.GymId)).FromKind);
    }

    [Fact]
    public async Task TheList_NamesOnlyWhoSharesInGyms_AndHoldsNoAccount()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, clara) = (await GymSectionNamesTests.PersonAsync(h, "Anna Berg"), await GymSectionNamesTests.PersonAsync(h, "Clara Stein", shares: true));
        foreach (var who in new[] { anna, clara })
        {
            await new ClimberKit(h, who).Comments.AddCommentAsync(w.BoulderId, "Nice");
            await BarAsync(h, w, who);
        }

        var bars = await BarsAs(h, w.Owner).ListAsync(w.GymId);

        Assert.Equal([null, "Clara Stein"], bars.Select(b => b.Name).Order());
        Assert.DoesNotContain(bars, b => b.Id == anna.Id || b.Id == clara.Id);
    }

    [Fact]
    public async Task ANumberOfAnotherGymsBar_LiftsAndTakesDownNothing()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await ClimberWhoWroteAsync(h, w);
        await BarAsync(h, w, climber);
        var bar = Assert.Single(await BarsAs(h, w.Owner).ListAsync(w.GymId));
        var (otherId, otherOwner) = await GymKit.GymAsync(h, "Another gym");

        await BarsAs(h, otherOwner).LiftAsync(otherId, bar.Id);
        await Assert.ThrowsAsync<UserFacingException>(() => BarsAs(h, otherOwner).TakeDownAsync(otherId, bar.Id));

        Assert.False((await MayAsync(h, w, climber.Id)).TakePart);
        Assert.Equal(1, (await ClimberKit.CountAsync(h, w.BoulderId)).Comments);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task AMerge_KeepsTheBar_WhicheverAccountHadIt(bool sourceBarred, bool targetBarred)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (source, target) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        await using (var db = h.CreateContext())
        {
            db.GymBars.AddRange(new[] { (source, sourceBarred), (target, targetBarred) }.Where(b => b.Item2)
                .Select(b => new GymBar { GymId = w.GymId, UserId = b.Item1.Id, BarredById = w.Owner.Id }));
            await db.SaveChangesAsync();
        }

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

        await using var after = h.CreateContext();
        Assert.Equal((target.Id, w.Owner.Id), await after.GymBars.Select(b => new ValueTuple<Guid, Guid?>(b.UserId, b.BarredById)).SingleAsync());
    }

    [Fact]
    public async Task Erasing_TakesTheirOwnBarAlong_AndOnlyTheirNameFromOneTheySet()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (barred, admin) = (await GymKit.AccountAsync(h, "barred"), await GymKit.AccountAsync(h, "admin"));
        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = barred.Id, BarredById = admin.Id });
            await db.SaveChangesAsync();
        }

        await EraseAsync(h, admin.Id);
        await using (var db = h.CreateContext())
        {
            Assert.Null((await db.GymBars.SingleAsync()).BarredById);
        }

        await EraseAsync(h, barred.Id);
        await using var after = h.CreateContext();
        Assert.Empty(await after.GymBars.ToListAsync());
    }

    internal static GymBarService BarsAs(WallTestHarness h, User who, IKioskContext? kiosk = null, IBetaVideoStorage? storage = null, IDbContextFactory<BlocwerkDbContext>? contexts = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymBarService(contexts ?? h.DbContextFactory, current, storage ?? h.BetaStorage, NullLogger<GymBarService>.Instance, kiosk);
    }

    /// <summary>The gym's owner bars the person, by the first comment they find of them.</summary>
    internal static async Task BarAsync(WallTestHarness h, SectionWorld w, User who) =>
        await BarsAs(h, w.Owner).BarAsync(w.GymId, ReportTargetKind.Comment, await CommentOfAsync(h, who.Id));

    private static async Task<Guid> CommentOfAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        return await db.BoulderComments.IgnoreQueryFilters().Where(c => c.UserId == userId).Select(c => c.Id).FirstAsync();
    }

    // One thing of this kind, on a boulder of its own.
    private static async Task<Guid> LeaveAsync(WallTestHarness h, Guid wallId, Guid userId, ReportTargetKind kind)
    {
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = wallId, Name = "Mine", CreatedByUserId = userId };
        var comment = new BoulderComment { BoulderId = boulder.Id, UserId = userId, Text = "Nice" };
        var clip = new BetaVideo { BoulderId = boulder.Id, UploadedByUserId = userId, ContentType = "video/mp4" };
        db.Boulders.Add(boulder);
        if (kind == ReportTargetKind.Comment)
        {
            db.BoulderComments.Add(comment);
        }

        if (kind == ReportTargetKind.BetaVideo)
        {
            db.BetaVideos.Add(clip);
        }

        await db.SaveChangesAsync();
        return kind switch
        {
            ReportTargetKind.Comment => comment.Id,
            ReportTargetKind.BetaVideo => clip.Id,
            _ => boulder.Id,
        };
    }

    private static async Task<User> ClimberWhoWroteAsync(WallTestHarness h, SectionWorld w)
    {
        var climber = await GymKit.AccountAsync(h, "climber");
        await using var db = h.CreateContext();
        db.BoulderComments.Add(new BoulderComment { BoulderId = w.BoulderId, UserId = climber.Id, Text = "Nice" });
        await db.SaveChangesAsync();
        return climber;
    }

    private static async Task<(bool Read, bool TakePart, bool Manage)> MayAsync(WallTestHarness h, SectionWorld w, Guid userId)
    {
        var answers = new List<bool>();
        foreach (var access in new[] { SectionAccess.Read, SectionAccess.TakePart, SectionAccess.Manage })
        {
            await using var db = h.CreateContext();
            db.CurrentUserId = userId;
            answers.Add(await GymClimberAccess.OpenAsync(db, w.SectionId, userId, access));
        }

        return (answers[0], answers[1], answers[2]);
    }

    private static async Task EraseAsync(WallTestHarness h, Guid userId)
    {
        await using (var db = h.CreateContext())
        {
            h.ActingUser = await db.Users.SingleAsync(u => u.Id == userId);
        }

        Assert.True(await DeletionFixture.CreateService(h, h.BetaStorage).DeleteAsync(userId));
    }
}
