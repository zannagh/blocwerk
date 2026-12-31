// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Attention;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Gyms;

namespace Blocwerk.Core.Tests.Attention;

/// <summary>A deleted gym's row stays in the database: nothing of it may still wait for anybody.</summary>
public sealed class AttentionRemovedGymTests
{
    [Fact]
    public async Task ADeletedGym_HasNothingLeftThatWaits()
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        await SeedWaitingAsync(h, w);
        var before = (await AttentionKit.As(h, w.Admin).ListAsync()).Entries;

        await w.RemoveAsync(h);

        var after = await AttentionKit.As(h, w.Admin).ListAsync();
        Assert.Contains(before, e => e.Kind == AttentionKind.NewGym);
        Assert.Contains(before, e => e.Kind == AttentionKind.GymClaim);
        Assert.Contains(before, e => e.Kind == AttentionKind.Report);
        Assert.Empty(after.Entries);
        Assert.Equal(0, await AttentionKit.As(h, w.Admin).CountAsync());
    }

    // A claim and a report of the gym; the gym itself is new, as the world seeds it without a look.
    private static async Task SeedWaitingAsync(WallTestHarness h, RemovedGymWorld w)
    {
        await using var db = h.CreateContext();
        var gym = db.Gyms.Single(g => g.Id == w.Gym.GymId);
        (gym.LookedAtAt, gym.LookedAtById) = (null, null);
        var section = db.Boulders.Single(b => b.Id == w.Gym.BoulderId).WallId;
        db.GymClaims.Add(new GymClaim { UserId = w.Climber.Id, GymId = w.Gym.GymId, Reason = "I run it." });
        db.ContentReports.Add(new ContentReport
        {
            WallId = section, GymId = w.Gym.GymId, ReporterId = w.Climber.Id, TargetKind = ReportTargetKind.Boulder,
            TargetId = w.Gym.BoulderId, TargetUserId = w.Gym.Moderator.Id, Reason = ReportReason.Spam,
        });
        await db.SaveChangesAsync();
    }
}
