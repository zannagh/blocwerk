// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Taking back what one wrote in a gym's section: only one's own, and never on a wall's kiosk tablet.</summary>
public sealed class GymSectionTakeBackTests
{
    [Fact]
    public async Task OnAKioskTablet_ASectionIsClosed_AlsoForWhatOneWroteThere()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await WithACommentAsync(h);
        await h.SeedWallAsync(holdCount: 0);
        await using var db = ContextOf(h, climber);
        Assert.True(await GymClimberAccess.MayTakeBackAsync(db, w.BoulderId));
        Assert.True(await ModerationRights.MayRemoveAsync(db, w.SectionId, climber.Id, climber.Id, CancellationToken.None));

        db.KioskWallId = h.WallId;

        Assert.False(await GymClimberAccess.OpenAsync(db, w.SectionId, climber.Id, SectionAccess.Read));
        Assert.False(await GymClimberAccess.MayTakeBackAsync(db, w.BoulderId));
        Assert.False(await ModerationRights.MayRemoveAsync(db, w.SectionId, climber.Id, climber.Id, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => RemoveCommentAsync(db));
    }

    [Fact]
    public async Task ASaveThatRemovesSomebodyElsesComment_IsRefused_OnesOwnIsNot()
    {
        using var h = new WallTestHarness();
        var (_, climber) = await WithACommentAsync(h);
        await using (var other = ContextOf(h, await GymKit.AccountAsync(h, "other")))
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => RemoveCommentAsync(other));
        }

        await using var own = ContextOf(h, climber);
        await RemoveCommentAsync(own);
        Assert.False(await own.BoulderComments.IgnoreQueryFilters().AnyAsync());
    }

    private static async Task<(SectionWorld World, User Climber)> WithACommentAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await new ClimberKit(h, climber).Comments.AddCommentAsync(w.BoulderId, "Nice one");
        return (w, climber);
    }

    private static BlocwerkDbContext ContextOf(WallTestHarness h, User who)
    {
        var db = h.CreateContext();
        db.CurrentUserId = who.Id;
        return db;
    }

    private static async Task RemoveCommentAsync(BlocwerkDbContext db)
    {
        db.BoulderComments.Remove(await db.BoulderComments.IgnoreQueryFilters().SingleAsync());
        await db.SaveChangesAsync();
    }
}
