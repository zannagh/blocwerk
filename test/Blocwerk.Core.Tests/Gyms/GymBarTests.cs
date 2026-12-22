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
        await BarsAs(h, w.Owner).BarAsync(w.GymId, climber.Id);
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

        await service.BarAsync(w.GymId, climber.Id);
        await service.BarAsync(w.GymId, climber.Id);
        Assert.Equal((true, false, false), await MayAsync(h, w, climber.Id));
        Assert.Equal([(climber.Id, "climber")], (await service.ListAsync(w.GymId)).Select(b => (b.UserId, b.Name)));

        await service.LiftAsync(w.GymId, climber.Id);
        await service.LiftAsync(w.GymId, climber.Id);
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
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        foreach (var who in new[] { w.Moderator, climber, (await GymKit.GymAsync(h, "Another gym")).Owner })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => BarsAs(h, who).BarAsync(w.GymId, climber.Id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => BarsAs(h, who).LiftAsync(w.GymId, climber.Id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => BarsAs(h, who).ListAsync(w.GymId));
        }

        await Assert.ThrowsAsync<KioskRestrictedException>(() => BarsAs(h, w.Owner, kiosk).BarAsync(w.GymId, climber.Id));
        var service = BarsAs(h, w.Owner);
        var stranger = await GymKit.AccountAsync(h, "stranger");
        Assert.Equal(GymBarService.NotFoundMessage, (await Assert.ThrowsAsync<InvalidOperationException>(() => service.BarAsync(w.GymId, stranger.Id))).Message);
        Assert.Equal(GymBarService.NotFoundMessage, (await Assert.ThrowsAsync<InvalidOperationException>(() => service.BarAsync(w.GymId, Guid.NewGuid()))).Message);
        Assert.Equal(GymBarService.MaintainerMessage, (await Assert.ThrowsAsync<UserFacingException>(() => service.BarAsync(w.GymId, w.Moderator.Id))).Message);
        Assert.Empty(await service.ListAsync(w.GymId));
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
