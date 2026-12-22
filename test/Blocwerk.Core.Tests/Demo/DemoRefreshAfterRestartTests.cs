// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// A refresh after what happens between two refreshes: the start-up backfill grouping the copied ticks into activities,
/// and the source wall being deleted.
/// </summary>
public sealed class DemoRefreshAfterRestartTests
{
    [Fact]
    public async Task ARefreshAfterTheActivityBackfill_Succeeds_AndLeavesNoActivityBehind()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);
        await ActivityBackfill.RunIfNeededAsync(h.RootContextFactory, NullLogger.Instance);
        var grouped = await DemoActivityUsersAsync(h, made.WallId);
        Assert.NotEmpty(grouped);

        await DemoSourceScenario.RefreshAsync(h, made.WallId);

        await using var db = h.CreateContext();
        Assert.Empty(await DemoActivityUsersAsync(h, made.WallId));
        Assert.False(await db.Activities.IgnoreQueryFilters().AnyAsync(x =>
            !db.Attempts.IgnoreQueryFilters().Any(a => a.ActivityId == x.Id)));
        Assert.Equal(made.Pseudonyms, await db.Users.IgnoreQueryFilters()
            .CountAsync(u => u.Identifier.StartsWith(DemoUsers.IdentifierPrefix) && !db.Walls.IgnoreQueryFilters().Any(w => w.OwnerId == u.Id)));
    }

    [Fact]
    public async Task AGhostActivityThatAlsoGroupsATickElsewhere_Stays_AndMovesOffTheDemo()
    {
        using var h = new WallTestHarness();
        await GhostActivityMovesOffTheDemoAsync(h);
    }

    [Fact]
    public async Task ARefreshOfADemoWhoseSourceIsDeleted_FailsAndKeepsTheSourcesId()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 2, generation: 1);
        var made = await DemoSourceScenario.CopyAsync(h);
        await h.WallService.DeleteWallAsync(h.WallId);

        var error = await Assert.ThrowsAsync<UserFacingException>(() => DemoSourceScenario.RefreshAsync(h, made.WallId));

        Assert.Equal("The source wall does not exist.", error.Message);
        await using var db = h.CreateContext();
        var demo = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == made.WallId);
        Assert.Equal(h.WallId, demo.DemoSourceWallId);
        Assert.Equal(made.Holds, await db.Holds.CountAsync(x => x.WallId == made.WallId));
    }

    /// <summary>
    /// The Ghost ticks on the source, the copy and the backfill group the demo's tick into an activity, and a later tick
    /// on the source joins it: the refresh keeps that activity and moves it to the source wall.
    /// </summary>
    internal static async Task GhostActivityMovesOffTheDemoAsync(WallTestHarness h)
    {
        var scenario = await DemoSourceScenario.SeedAsync(h);
        await GhostTickAsync(h, scenario.Published, activityId: null);
        var made = await DemoSourceScenario.CopyAsync(h);
        await ActivityBackfill.RunIfNeededAsync(h.RootContextFactory, NullLogger.Instance);
        Guid shared;
        await using (var read = h.CreateContext())
        {
            shared = await read.Activities.IgnoreQueryFilters()
                .Where(x => x.WallId == made.WallId && x.UserId == GhostUser.Id).Select(x => x.Id).SingleAsync();
        }

        await GhostTickAsync(h, scenario.Published, shared);

        await DemoSourceScenario.RefreshAsync(h, made.WallId);

        await using var db = h.CreateContext();
        var kept = await db.Activities.IgnoreQueryFilters().SingleAsync(x => x.Id == shared);
        Assert.Equal(h.WallId, kept.WallId);
    }

    private static async Task GhostTickAsync(WallTestHarness h, Guid boulderId, Guid? activityId)
    {
        await using var db = h.CreateContext();
        db.Attempts.Add(new Attempt { BoulderId = boulderId, UserId = GhostUser.Id, Type = AttemptType.Attempt, ActivityId = activityId });
        await db.SaveChangesAsync();
    }

    private static async Task<List<Guid>> DemoActivityUsersAsync(WallTestHarness h, Guid demoId)
    {
        await using var db = h.CreateContext();
        return await db.Activities.IgnoreQueryFilters().Where(x => x.WallId == demoId).Select(x => x.UserId).Distinct().ToListAsync();
    }
}
