// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>On a real database: the daily limits on comments and videos hold for somebody who sends several at the same moment.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresSectionPostLimitTests
{
    private const int AtOnce = 8;

    [PostgresFact]
    public async Task WithOneCommentLeftForToday_OfManyAtOnce_ExactlyOneIsPosted()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        var climber = await ClimberWithOneLeftAsync(h, w, ActivityType.CommentAdded, SectionLimits.Comments);

        await ExactlyOneAsync(i => new ClimberKit(h, climber).Comments.AddCommentAsync(w.BoulderId, $"Nice {i}"));

        await using var db = h.CreateContext();
        Assert.Equal(1, await db.BoulderComments.IgnoreQueryFilters().CountAsync(c => c.UserId == climber.Id));
        Assert.Equal(SectionLimits.Comments, await db.ActivityLog.IgnoreQueryFilters().CountAsync(e => e.UserId == climber.Id));
    }

    [PostgresFact]
    public async Task WithOneVideoLeftForToday_OfManyAtOnce_ExactlyOneIsAdded()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        var climber = await ClimberWithOneLeftAsync(h, w, ActivityType.BetaVideoUploaded, SectionLimits.Videos);

        await ExactlyOneAsync(_ => new ClimberKit(h, climber).AddVideoAsync(w.BoulderId));

        await using var db = h.CreateContext();
        Assert.Equal(1, await db.BetaVideos.IgnoreQueryFilters().CountAsync(v => v.UploadedByUserId == climber.Id));
        Assert.Equal(SectionLimits.Videos, await db.ActivityLog.IgnoreQueryFilters().CountAsync(e => e.UserId == climber.Id));
    }

    private static async Task<User> ClimberWithOneLeftAsync(WallTestHarness h, SectionWorld w, ActivityType type, int limit)
    {
        var climber = await GymKit.AccountAsync(h, "climber");
        await using var db = h.CreateContext();
        db.ActivityLog.AddRange(Enumerable.Range(0, limit - 1).Select(_ => new ActivityLogEntry
        {
            WallId = w.SectionId, BoulderId = w.BoulderId, UserId = climber.Id, Type = type, Timestamp = DateTimeOffset.UtcNow.AddHours(-1),
        }));
        await db.SaveChangesAsync();
        return climber;
    }

    private static async Task ExactlyOneAsync(Func<int, Task> add)
    {
        var refusals = await Task.WhenAll(Enumerable.Range(0, AtOnce).Select(i => Task.Run(async () =>
        {
            try
            {
                await add(i);
                return null;
            }
            catch (UserFacingException ex)
            {
                return ex.Message;
            }
        })));

        Assert.Single(refusals, r => r is null);
        Assert.Equal(AtOnce - 1, refusals.Count(r => r == SectionLimits.Message));
    }
}
