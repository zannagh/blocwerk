// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Demo;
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
    public async Task ARefreshOfADemoWhoseSourceIsDeleted_FailsAndKeepsTheSourcesId()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 2, generation: 1);
        var made = await DemoSourceScenario.CopyAsync(h);
        await h.WallService.DeleteWallAsync(h.WallId);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => DemoSourceScenario.RefreshAsync(h, made.WallId));

        Assert.Equal("The source wall does not exist.", error.Message);
        await using var db = h.CreateContext();
        var demo = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == made.WallId);
        Assert.Equal(h.WallId, demo.DemoSourceWallId);
        Assert.Equal(made.Holds, await db.Holds.CountAsync(x => x.WallId == made.WallId));
    }

    private static async Task<List<Guid>> DemoActivityUsersAsync(WallTestHarness h, Guid demoId)
    {
        await using var db = h.CreateContext();
        return await db.Activities.IgnoreQueryFilters().Where(x => x.WallId == demoId).Select(x => x.UserId).Distinct().ToListAsync();
    }
}
