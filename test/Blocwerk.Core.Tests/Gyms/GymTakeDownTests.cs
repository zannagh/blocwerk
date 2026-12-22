// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Taking down everything somebody barred added to a gym's sections.</summary>
public sealed class GymTakeDownTests
{
    [Fact]
    public async Task EverythingOfThePersonGoes_InEverySectionOfThisGym_ButTheirLogs_AndNobodyElses()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var w = await SectionKit.WorldAsync(h);
        var user = await GymKit.AccountAsync(h, "climber");
        var slab = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Slab");
        var (own, elsewhere) = (await BoulderAsync(h, slab.Id, user.Id), await BoulderAsync(h, h.WallId, user.Id));
        var climber = new ClimberKit(h, user);
        foreach (var boulder in new[] { w.BoulderId, own })
        {
            foreach (var write in climber.Writes(boulder).Values)
            {
                await write();
            }
        }

        await using (var db = h.CreateContext())
        {
            db.GradeVotes.Add(new GradeVote { BoulderId = w.BoulderId, UserId = user.Id, Lap = 1, Grade = "6A" });
            db.BoulderComments.Add(new BoulderComment { BoulderId = elsewhere, UserId = user.Id, Text = "On a wall" });
            await db.SaveChangesAsync();
        }

        await new ClimberKit(h, w.Moderator).Comments.AddCommentAsync(w.BoulderId, "Ours");
        var service = GymBarTests.BarsAs(h, w.Owner);
        Assert.Equal(GymBarService.BarFirstMessage, (await Assert.ThrowsAsync<UserFacingException>(() => service.TakeDownAsync(w.GymId, user.Id))).Message);
        await GymBarTests.BarAsync(h, w, user);
        var bar = Assert.Single(await service.ListAsync(w.GymId)).Id;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymBarTests.BarsAs(h, w.Moderator).TakeDownAsync(w.GymId, bar));

        Assert.Equal(8, await service.TakeDownAsync(w.GymId, bar));
        Assert.Equal(0, await service.TakeDownAsync(w.GymId, bar));

        Assert.Equal((1, 1, 0, 0), await ClimberKit.CountAsync(h, w.BoulderId));
        Assert.Equal((0, 1, 0, 0), await ClimberKit.CountAsync(h, own));
        Assert.Equal((1, 0, 0, 0), await ClimberKit.CountAsync(h, elsewhere));
        await using var after = h.CreateContext();
        Assert.Equal([own], await after.Boulders.IgnoreQueryFilters().Where(b => b.IsArchived).Select(b => b.Id).ToListAsync());
        Assert.Empty(await after.GradeVotes.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(
            new[] { w.SectionId, slab.Id }.SelectMany(id => new[] { $"3 in section {id}", $"1 videos in section {id}" }).Order(),
            (await after.GymLog.Where(e => e.Type == GymLogType.ContentTakenDown).Select(e => e.Details).ToListAsync()).Order());
    }

    private static async Task<Guid> BoulderAsync(WallTestHarness h, Guid wallId, Guid userId)
    {
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = wallId, Name = "Mine", CreatedByUserId = userId };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }
}
