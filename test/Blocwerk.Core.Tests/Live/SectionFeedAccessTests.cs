// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Live;

/// <summary>A gym section's feed: who reads it, and that it says what changed and nothing of who or what.</summary>
public sealed class SectionFeedAccessTests
{
    [Fact]
    public async Task AClimber_GetsSignals_WithNoNameAndNoText()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (writer, reader) = (await GymKit.AccountAsync(h, "writer"), await GymKit.AccountAsync(h, "reader"));
        await using var world = await LiveWorld.StartAsync(h);
        var before = await world.Feed.CurrentAsync();
        await new ClimberKit(h, writer).Comments.AddCommentAsync(w.BoulderId, "Nice heel hook");

        foreach (var who in new[] { reader, w.Moderator })
        {
            var viewer = (await ViewerAsync(h, w.SectionId, who))!;
            var events = await ReadAsync(h, world, w.SectionId, viewer, before);

            var comment = Assert.Single(events, e => e.Kind == FeedKinds.CommentAdded);
            Assert.Equal(w.BoulderId, comment.BoulderId);
            Assert.All(events, e => Assert.True(e.Actor is null && e.Data is null && e.Hydrated is null));
        }
    }

    [Fact]
    public async Task ADraftsRows_ReachItsGymsPeople_AndNoClimber()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var reader = await GymKit.AccountAsync(h, "reader");
        await using var world = await LiveWorld.StartAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.IsDraft, true));
        }

        var before = await world.Feed.CurrentAsync();
        await new ClimberKit(h, w.Moderator).Comments.AddCommentAsync(w.BoulderId, "Not yet");

        var climber = (await ViewerAsync(h, w.SectionId, reader))!;
        var moderator = (await ViewerAsync(h, w.SectionId, w.Moderator))!;

        Assert.DoesNotContain(await ReadAsync(h, world, w.SectionId, climber, before), e => e.Kind == FeedKinds.CommentAdded);
        Assert.Contains(await ReadAsync(h, world, w.SectionId, moderator, before), e => e.Kind == FeedKinds.CommentAdded);
    }

    [Fact]
    public async Task SomebodyBlocked_SendsTheBlockerNoRow()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (writer, reader) = (await GymKit.AccountAsync(h, "writer"), await GymKit.AccountAsync(h, "reader"));
        await using var world = await LiveWorld.StartAsync(h);
        await using (var db = h.CreateContext())
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = reader.Id, BlockedId = writer.Id });
            await db.SaveChangesAsync();
        }

        var before = await world.Feed.CurrentAsync();
        await new ClimberKit(h, writer).Comments.AddCommentAsync(w.BoulderId, "Hello");

        var viewer = (await ViewerAsync(h, w.SectionId, reader))!;

        Assert.DoesNotContain(await ReadAsync(h, world, w.SectionId, viewer, before), e => e.Kind == FeedKinds.CommentAdded);
    }

    [Fact]
    public async Task AClosedSection_AndAHiddenGym_HaveNoViewerForAClimber()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var reader = await GymKit.AccountAsync(h, "reader");
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
        }

        Assert.Null(await ViewerAsync(h, w.SectionId, reader));
        Assert.NotNull(await ViewerAsync(h, w.SectionId, w.Moderator));
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, true));
        }

        await GymKit.HideAsync(h, w.GymId);
        Assert.Null(await ViewerAsync(h, w.SectionId, reader));
    }

    [Fact]
    public async Task TheGate_GivesASectionToTheFeedRoutesOnly()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var reader = await GymKit.AccountAsync(h, "reader");
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(reader);
        var session = new FeedSession(new FeedCaller(true, false, false, null), current, Kiosk: null, KioskKeys: null);
        await using var db = h.CreateContext();

        var documents = await FeedAccessGate.ForWallAsync(db, w.SectionId, null, session, default);
        var feed = await FeedAccessGate.ForWallAsync(db, w.SectionId, null, session, default, sections: true);

        Assert.Equal(FeedAccessRefusal.NoAccess, documents.Refusal);
        Assert.True(feed.Viewer is { IsSectionReader: true, RunsGym: false });
    }

    private static async Task<FeedViewer?> ViewerAsync(WallTestHarness h, Guid sectionId, User who)
    {
        await using var db = h.CreateContext();
        return await FeedSectionReaders.ForUserAsync(db, sectionId, who.Id);
    }

    private static async Task<IReadOnlyList<FeedEnvelope>> ReadAsync(
        WallTestHarness h, LiveWorld world, Guid sectionId, FeedViewer viewer, FeedCursor after)
    {
        var catchUp = new FeedCatchUp(world.Feed, () => TestDb.Create(h.DbContextFactory.ConnectionString));
        var changes = await catchUp.ReadWallAsync(sectionId, viewer, after.ToString(), limit: null);
        return changes.Events;
    }
}
