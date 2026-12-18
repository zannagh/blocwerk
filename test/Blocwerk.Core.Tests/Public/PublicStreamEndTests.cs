// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// An open stream of a visitor ends when the wall stops being readable by anyone: its owner makes it private, or an
/// update starts. Each of those appends <c>wall.updated</c>, on which every stream decides its access again.
/// </summary>
public sealed class PublicStreamEndTests
{
    [Fact]
    public async Task AVisitorsStream_Ends_WhenTheOwnerMakesTheWallPrivate()
    {
        await using var f = await PublicFixtureAsync();
        await using var run = FeedStreamRun.Open(f, "?after=" + await f.BeginningAsync());
        await f.CommitAsync(true, f.Row(FeedKinds.HoldChanged));
        await run.Body.WaitUntilAsync(b => b.Events.Count == 1);

        f.Caller = f.Harness.Owner;

        // Nothing but the service writes here: its own wall.updated, woken on its commit, is what ends the stream.
        var changed = await new PublicWallService(
            new FeedDbContextFactory(f.Harness, f.Signal), f.CurrentUser, PublicWallsSwitch.On, new DataDocumentStore(),
            NullLogger<PublicWallService>.Instance)
            .MakePrivateAsync(f.WallId);
        f.Caller = null;
        await run.EndedAsync();

        Assert.True(changed);

        AssertEndedForAccess(run);
    }

    [Fact]
    public async Task AVisitorsStream_Ends_WhenAnUpdateOfTheWallStarts()
    {
        await using var f = await PublicFixtureAsync();
        await using var run = FeedStreamRun.Open(f, "?after=" + await f.BeginningAsync());
        await f.CommitAsync(true, f.Row(FeedKinds.HoldChanged));
        await run.Body.WaitUntilAsync(b => b.Events.Count == 1);

        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == f.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.UnderMaintenance, true));
        }

        // Starting an update saves the wall, which appends wall.updated (the same row the app writes).
        await f.CommitAsync(true, f.Row(FeedKinds.WallUpdated, entityId: f.WallId));
        await run.EndedAsync();

        AssertEndedForAccess(run);
    }

    private static void AssertEndedForAccess(FeedStreamRun run)
    {
        var bye = run.Body.Frames[^1];
        Assert.Equal(FeedStreamEvents.Bye, bye.Event);
        Assert.Equal(FeedStreamEvents.ByeAccess, JsonSerializer.Deserialize<FeedStreamBye>(bye.Data!, FeedJson.Options)!.Reason);
    }

    private static async Task<FeedRouteFixture> PublicFixtureAsync()
    {
        var f = new FeedRouteFixture();
        await f.StartAsync();
        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == f.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsPublic, true));
        }

        f.Caller = null;
        return f;
    }
}
