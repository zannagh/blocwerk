// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Tests.Grades;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Live;

/// <summary>The rows of a grade discussion: who is sent them, and that a removal and a lapse write one.</summary>
public sealed class DiscussionRowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnAWall_SomebodyBlockedOrHidden_SendsTheReaderNoRow(bool blocked)
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h);
        var (talker, reader) = (await s.ClimberAsync("talker"), await s.ClimberAsync("reader"));
        await s.VoteAsync(talker, "6B");
        await using var world = await LiveWorld.StartAsync(h);
        var before = await world.Feed.CurrentAsync();
        await Discussions(h, talker).PostAsync(s.BoulderId, 1, "The top is far.");
        await HideAsync(h, talker, reader, blocked);

        Assert.DoesNotContain(
            await ReadAsync(h, world, h.WallId, FeedViewer.Member(reader.Id), before), e => e.Kind == FeedKinds.DiscussionChanged);
        Assert.Contains(
            await ReadAsync(h, world, h.WallId, FeedViewer.Member(blocked ? h.Owner.Id : talker.Id), before),
            e => e.Kind == FeedKinds.DiscussionChanged);
    }

    // A blocked person stays listed there under a made-up name, a hidden account is not listed at all: the feed follows.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InASection_TheSignalFollowsWhatIsListed(bool blocked)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (talker, reader) = (await GymKit.AccountAsync(h, "talker"), await GymKit.AccountAsync(h, "reader"));
        await DisputeAsync(h, w, talker);
        await using var world = await LiveWorld.StartAsync(h);
        var before = await world.Feed.CurrentAsync();
        await Discussions(h, talker).PostAsync(w.BoulderId, 1, "The top is far.");
        await HideAsync(h, talker, reader, blocked);

        FeedViewer viewer;
        await using (var db = h.CreateContext())
        {
            viewer = (await FeedSectionReaders.ForUserAsync(db, w.SectionId, reader.Id))!;
        }

        var sent = (await ReadAsync(h, world, w.SectionId, viewer, before)).Where(e => e.Kind == FeedKinds.DiscussionChanged).ToList();
        Assert.Equal(blocked ? 1 : 0, sent.Count);
        Assert.All(sent, e => Assert.Null(e.Actor));
    }

    [Fact]
    public async Task AModeratorsRemoval_WritesItsRow()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h);
        var talker = await s.ClimberAsync("talker");
        await s.VoteAsync(talker, "6B");
        await using var world = await LiveWorld.StartAsync(h);
        var message = await Discussions(h, talker).PostAsync(s.BoulderId, 1, "The top is far.");
        var before = await world.Feed.CurrentAsync();

        await using (var db = h.CreateContext())
        {
            Assert.Equal(1, await GradeDisputeRemoval.RemoveAsync(db, message.Id, NullLogger.Instance, default));
        }

        var row = Assert.Single(await ReadAsync(h, world, h.WallId, FeedViewer.Member(h.Owner.Id), before));
        Assert.Equal((FeedKinds.DiscussionChanged, message.Id, s.BoulderId), (row.Kind, row.EntityId!.Value, row.BoulderId!.Value));
    }

    [Fact]
    public async Task ASuspendedVoter_LapsesTheDiscussion_WithARow()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h);
        var talker = await s.ClimberAsync("talker");
        await s.VoteAsync(talker, "6B");
        await using var world = await LiveWorld.StartAsync(h);
        var before = await world.Feed.CurrentAsync();

        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == talker.Id)
                .ExecuteUpdateAsync(x => x.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
            await GradeDisputeThreads.LapseAsync(db, [s.BoulderId]);
        }

        Assert.Contains(
            await ReadAsync(h, world, h.WallId, FeedViewer.Member(h.Owner.Id), before), e => e.Kind == FeedKinds.DiscussionChanged);
    }

    private static async Task DisputeAsync(WallTestHarness h, SectionWorld w, User talker)
    {
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == w.BoulderId)
                .ExecuteUpdateAsync(x => x.SetProperty(b => b.Grade, "6A").SetProperty(b => b.CreatedByUserId, w.Owner.Id));
        }

        await new ClimberKit(h, talker).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await GymSectionGradeTests.As(h, talker).CastAsync(w.BoulderId, 1, "6B", seen: null);
    }

    private static async Task HideAsync(WallTestHarness h, User talker, User reader, bool blocked)
    {
        if (!blocked)
        {
            h.DbContextFactory.HiddenAccountIds = [talker.Id];
            return;
        }

        await using var db = h.CreateContext();
        db.UserBlocks.Add(new UserBlock { BlockerId = reader.Id, BlockedId = talker.Id });
        await db.SaveChangesAsync();
    }

    private static async Task<IReadOnlyList<FeedEnvelope>> ReadAsync(
        WallTestHarness h, LiveWorld world, Guid wallId, FeedViewer viewer, FeedCursor after)
    {
        var catchUp = new FeedCatchUp(world.Feed, () => h.DbContextFactory.CreateDbContext());
        return (await catchUp.ReadWallAsync(wallId, viewer, after.ToString(), limit: null)).Events;
    }

    private static GradeDisputeThreadService Discussions(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GradeDisputeThreadService(h.DbContextFactory, current, NullLogger<GradeDisputeThreadService>.Instance);
    }
}
