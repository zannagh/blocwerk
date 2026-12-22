// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// A refresh copies the source again into the same demo wall: same id and share token, the source's content as it is
/// now, new pseudonyms with the old ones deleted, and one <c>wall.resync</c> for readers. Refreshing again changes
/// nothing more, and two refreshes at once run one after the other.
/// </summary>
public sealed class DemoWallRefreshTests
{
    [Fact]
    public async Task ARefresh_KeepsTheIdAndToken_AndCopiesTheSourceAsItIsNow()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);
        await using (var seed = h.CreateContext())
        {
            (await seed.Boulders.SingleAsync(b => b.Id == s.Published)).Name = "Crimp line, renamed";
            (await seed.Boulders.SingleAsync(b => b.Id == s.Draft)).IsDraft = false;
            (await seed.Walls.SingleAsync(w => w.Id == h.WallId)).Name = "Attic";
            await seed.SaveChangesAsync();
        }

        var refreshed = await DemoSourceScenario.RefreshAsync(h, made.WallId);

        Assert.Equal((made.WallId, made.ShareToken), (refreshed.WallId, refreshed.ShareToken));
        Assert.Equal(3, refreshed.Boulders);
        await using var db = h.CreateContext();
        var wall = await db.Walls.SingleAsync(w => w.Id == made.WallId);
        Assert.Equal(("Attic · Demo", made.ShareToken, true, h.WallId), (wall.Name, wall.ShareToken, wall.IsDemo, wall.DemoSourceWallId));
        var names = await db.Boulders.Where(b => b.WallId == made.WallId).Select(b => b.Name).ToListAsync();
        Assert.Equal(["Crimp line, renamed", "Crimp line, sit", "Draft"], names.Order());
        Assert.Equal(1, await db.WallPanels.CountAsync(p => p.WallId == made.WallId));
        Assert.Equal(refreshed.Holds, await db.Holds.CountAsync(x => x.WallId == made.WallId));
    }

    [Fact]
    public async Task ARefresh_DeletesTheOldPseudonyms_AndKeepsTheOwner()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);
        var before = await DemoAccountsAsync(h);

        await DemoSourceScenario.RefreshAsync(h, made.WallId);

        var after = await DemoAccountsAsync(h);
        await using var db = h.CreateContext();
        var owner = (await db.Walls.SingleAsync(w => w.Id == made.WallId)).OwnerId;
        Assert.Equal(made.Pseudonyms + 1, before.Count);
        Assert.Equal([owner], before.Intersect(after));
        Assert.Equal(before.Count, after.Count);
    }

    [Fact]
    public async Task RefreshingAgain_LeavesTheSameContent()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);
        var copied = await ShapeAsync(h, made.WallId);

        await DemoSourceScenario.RefreshAsync(h, made.WallId);
        var once = await ShapeAsync(h, made.WallId);
        await DemoSourceScenario.RefreshAsync(h, made.WallId);
        var twice = await ShapeAsync(h, made.WallId);

        Assert.Equal(once, twice);
        Assert.Equal(copied, twice);
    }

    [Fact]
    public async Task ARefresh_TellsReadersToReload_WithOneResync()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);
        var seq = await LastSeqAsync(h);

        // The harness's root contexts carry no feed interceptor; production's do, so attach it: the save must add no
        // wall row of its own to the one the clear appends.
        ((TestRootDbContextFactory)h.RootContextFactory).Interceptors = [StructureFeedKit.Interceptor()];

        await DemoSourceScenario.RefreshAsync(h, made.WallId);

        await using var db = h.CreateContext();
        var rows = await db.WallChanges.IgnoreQueryFilters().Where(c => c.WallId == made.WallId && c.Seq > seq).ToListAsync();

        // One row for everyone who views the wall. Besides it only the pseudonyms' own tick and rating rows are kept (a
        // silent scope drops the wall's rows, not a user's own), and those reach nobody: no one signs in as a pseudonym.
        var row = Assert.Single(rows, r => r.Audience != FeedAudience.User);
        Assert.Equal((FeedAudience.Wall, FeedKinds.WallResync), (row.Audience, row.Kind));
        Assert.Contains(DemoWallCopy.ResyncReason, row.DataJson!);
        var pseudonyms = await DemoAccountsAsync(h);
        pseudonyms.Remove((await db.Walls.SingleAsync(w => w.Id == made.WallId)).OwnerId);
        Assert.All(rows.Where(r => r != row), r => Assert.Contains(r.AudienceUserId!.Value, pseudonyms));
        Assert.False(await db.WallChanges.IgnoreQueryFilters().AnyAsync(c => c.WallId == h.WallId && c.Seq > seq));
    }

    [Fact]
    public async Task ARefreshFromAnEmptiedSource_StillTellsReadersToReload()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 2, generation: 1);
        var made = await DemoSourceScenario.CopyAsync(h);
        await using (var seed = h.CreateContext())
        {
            seed.Holds.RemoveRange(await seed.Holds.Where(x => x.WallId == h.WallId).ToListAsync());
            await seed.SaveChangesAsync();
        }

        var seq = await LastSeqAsync(h);
        ((TestRootDbContextFactory)h.RootContextFactory).Interceptors = [StructureFeedKit.Interceptor()];

        await DemoSourceScenario.RefreshAsync(h, made.WallId);

        await using var db = h.CreateContext();
        Assert.False(await db.Holds.AnyAsync(x => x.WallId == made.WallId));
        var row = Assert.Single(await db.WallChanges.IgnoreQueryFilters().Where(c => c.WallId == made.WallId && c.Seq > seq).ToListAsync());
        Assert.Equal((FeedAudience.Wall, FeedKinds.WallResync), (row.Audience, row.Kind));
    }

    [Fact]
    public async Task TwoRefreshesAtOnce_RunOneAfterTheOther()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);
        var expected = await ShapeAsync(h, made.WallId);

        var results = await Task.WhenAll(
            DemoSourceScenario.RefreshAsync(h, made.WallId), DemoSourceScenario.RefreshAsync(h, made.WallId));

        Assert.All(results, r => Assert.Equal(made.WallId, r.WallId));
        Assert.Equal(expected, await ShapeAsync(h, made.WallId));
        Assert.Equal(made.Pseudonyms + 1, (await DemoAccountsAsync(h)).Count);
    }

    [Fact]
    public async Task OnlyADemoWall_IsRefreshed()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);

        await Assert.ThrowsAsync<UserFacingException>(() => DemoSourceScenario.RefreshAsync(h, h.WallId));
        await Assert.ThrowsAsync<UserFacingException>(() => DemoSourceScenario.RefreshAsync(h, Guid.NewGuid()));
    }

    private static async Task<List<Guid>> DemoAccountsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.Users.IgnoreQueryFilters().Where(u => u.Identifier.StartsWith(DemoUsers.IdentifierPrefix))
            .Select(u => u.Id).ToListAsync();
    }

    /// <summary>The demo's row counts per copied table, which a repeat copy of an unchanged source keeps.</summary>
    private static async Task<string> ShapeAsync(WallTestHarness h, Guid demoId)
    {
        await using var db = h.CreateContext();
        db.HiddenAccountIds = [];
        var counts = new[]
        {
            await db.Boulders.CountAsync(b => b.WallId == demoId),
            await db.BoulderHolds.CountAsync(b => b.Boulder.WallId == demoId),
            await db.BoulderSetters.CountAsync(b => b.Boulder.WallId == demoId),
            await db.Attempts.CountAsync(a => a.Boulder.WallId == demoId),
            await db.BoulderRatings.CountAsync(r => r.Boulder.WallId == demoId),
            await db.Holds.CountAsync(x => x.WallId == demoId),
            await db.HoldLinks.CountAsync(x => x.WallId == demoId),
            await db.WallPanels.CountAsync(x => x.WallId == demoId),
            await db.WallSegments.CountAsync(x => x.WallId == demoId),
            await db.WallStyles.CountAsync(x => x.WallId == demoId),
            await db.WallHoldTypes.CountAsync(x => x.WallId == demoId),
        };
        return string.Join(",", counts);
    }

    private static async Task<long> LastSeqAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.WallChanges.IgnoreQueryFilters().MaxAsync(c => (long?)c.Seq) ?? 0;
    }
}
