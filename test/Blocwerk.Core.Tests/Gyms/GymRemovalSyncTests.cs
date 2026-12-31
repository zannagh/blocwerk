// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A phone that was offline still hears of its owner's ticks after the gym's feed rows are gone.</summary>
public sealed class GymRemovalSyncTests
{
    [Fact]
    public async Task EveryClimberOfTheGym_IsToldToReloadTheirOwn()
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        var undid = await GymKit.AccountAsync(h, "undid");
        var marked = await GymKit.AccountAsync(h, "marked");
        await using (var db = h.CreateContext())
        {
            // Somebody whose only trace is a row of their own: they took their tick back.
            db.WallChanges.Add(new()
            {
                Kind = FeedKinds.TickMine, WallId = w.Gym.SectionId, BoulderId = w.Gym.BoulderId, EntityId = Guid.NewGuid(),
                Audience = FeedAudience.User, AudienceUserId = undid.Id, ActorUserId = undid.Id,
            });
            // And somebody who only marked a boulder, long ago.
            db.BoulderProjects.Add(new() { BoulderId = w.Unlogged, UserId = marked.Id });
            await db.SaveChangesAsync();
        }

        await w.RemoveAsync(h);

        await using var after = h.CreateContext();
        var told = await after.WallChanges.Where(c => c.Kind == FeedKinds.UserResync && c.WallId == null).Select(c => c.AudienceUserId).ToListAsync();
        Assert.Equal(new Guid?[] { w.Climber.Id, undid.Id, marked.Id }.Order(), told.Order());
    }
}
