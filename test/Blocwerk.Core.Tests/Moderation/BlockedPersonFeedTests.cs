// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// The live feed hydrates without a session user, so the Blocked query filter cannot narrow it: a blocked person's
/// comments, clips and activity reach everyone but the blocker (<see cref="FeedBlocks"/>), live and on catch-up, and a
/// block or unblock counts for every delivery after it.
/// </summary>
public sealed class BlockedPersonFeedTests : IAsyncLifetime
{
    private readonly InProcessFeedSignal signal = new();
    private readonly SocialFeedFixture fixture;
    private readonly WallFeed feed;
    private readonly WallFeedHub hub;
    private readonly FeedCatchUp catchUp;
    private Guid boulder;
    private User blocked = null!;
    private User other = null!;

    public BlockedPersonFeedTests()
    {
        fixture = new SocialFeedFixture(signal: signal);
        var connectionString = fixture.Harness.DbContextFactory.ConnectionString;
        feed = new WallFeed(() => TestDb.Create(connectionString), NullLogger<WallFeed>.Instance);
        hub = new WallFeedHub(feed, signal, () => TestDb.Create(connectionString), NullLogger<WallFeedHub>.Instance);
        catchUp = new FeedCatchUp(feed, () => TestDb.Create(connectionString));
    }

    public async Task InitializeAsync()
    {
        boulder = await fixture.SeedAsync();
        blocked = await fixture.Harness.AddMemberAsync("blocked@test", WallRole.Member);
        other = await fixture.Harness.AddMemberAsync("other@test", WallRole.Member);
        await hub.StartAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        await hub.StopAsync(CancellationToken.None);
        hub.Dispose();
        fixture.Dispose();
    }

    [Fact]
    public async Task ABlockedPersonsCommentActivityAndClip_SkipTheBlockerLive_AndReachOthers()
    {
        await BlockAsync(true);
        var blocker = await SubscribeAsync(FeedViewer.Member(fixture.OwnerId));
        var bystander = await SubscribeAsync(FeedViewer.Member(other.Id));

        var personal = await PersonalRowsAsync();
        var sentinel = await SentinelAsync(blocker, bystander);

        Assert.Empty(Received(blocker, sentinel).Intersect(personal));
        Assert.Equal(personal.Order(), Received(bystander, sentinel).Intersect(personal).Order());
    }

    [Fact]
    public async Task AnUnblock_LetsTheNextRowsThrough_AndABlockStopsThem_WithoutResubscribing()
    {
        var blocker = await SubscribeAsync(FeedViewer.Member(fixture.OwnerId));

        // A sentinel after each row: the block that counts is the one in place when the row is delivered.
        var before = await CommentAsync();
        await SentinelAsync(blocker);
        await BlockAsync(true);
        var during = await CommentAsync();
        await SentinelAsync(blocker);
        await BlockAsync(false);
        var after = await CommentAsync();
        var sentinel = await SentinelAsync(blocker);

        Assert.Equal([before, after], Received(blocker, sentinel).Intersect([before, during, after]));
    }

    [Fact]
    public async Task OnCatchUp_TheBlockerMissesTheBlockedPersonsRows_AndOthersGetThem()
    {
        var start = (await feed.CurrentAsync()).ToString();
        var personal = await PersonalRowsAsync();
        await BlockAsync(true);

        Assert.Empty((await CaughtUpAsync(FeedViewer.Member(fixture.OwnerId), start)).Intersect(personal));
        Assert.Equal(personal.Order(), (await CaughtUpAsync(FeedViewer.Member(other.Id), start)).Intersect(personal).Order());
    }

    private async Task BlockAsync(bool on)
    {
        await using var db = fixture.Harness.CreateContext();
        if (on)
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = fixture.OwnerId, BlockedId = blocked.Id });
            await db.SaveChangesAsync();
        }
        else
        {
            await db.UserBlocks.Where(b => b.BlockerId == fixture.OwnerId).ExecuteDeleteAsync();
        }
    }

    private async Task<Guid> CommentAsync()
    {
        var comment = new BoulderComment { BoulderId = boulder, UserId = blocked.Id, Text = "beta" };
        await fixture.AddAsync(comment, blocked.Id);
        return comment.Id;
    }

    // One comment, one activity entry and one clip by the blocked person; the ids their rows carry.
    private async Task<List<Guid>> PersonalRowsAsync()
    {
        var comment = await CommentAsync();
        var entry = new ActivityLogEntry { WallId = fixture.WallId, BoulderId = boulder, UserId = blocked.Id, Type = ActivityType.AttemptLogged };
        await fixture.AddAsync(entry, blocked.Id);
        var video = new BetaVideo { BoulderId = boulder, UploadedByUserId = blocked.Id, StoragePath = "v.mp4", ContentType = "video/mp4" };
        await fixture.AddAsync(video, blocked.Id);
        return [comment, entry.Id, video.Id];
    }

    private static List<Guid> Received(RecordingFeedSubscriber viewer, Guid sentinel) =>
        viewer.Events.TakeWhile(e => e.EntityId != sentinel).Where(e => e.EntityId is not null).Select(e => e.EntityId!.Value).ToList();

    private async Task<List<Guid>> CaughtUpAsync(FeedViewer viewer, string after) =>
        (await catchUp.ReadWallAsync(fixture.WallId, viewer, after, null)).Events
            .Where(e => e.EntityId is not null).Select(e => e.EntityId!.Value).ToList();

    // A row every viewer receives: once each has it, everything before it was delivered, so a missing event is withheld.
    private async Task<Guid> SentinelAsync(params RecordingFeedSubscriber[] viewers)
    {
        var sentinel = new WallImage { WallId = fixture.WallId, StoragePath = "s.jpg", ContentType = "image/jpeg" };
        await fixture.AddAsync(sentinel);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!viewers.All(v => v.Events.Any(e => e.EntityId == sentinel.Id)))
        {
            Assert.True(DateTime.UtcNow < deadline, "the sentinel never arrived");
            await Task.Delay(20);
        }

        return sentinel.Id;
    }

    private async Task<RecordingFeedSubscriber> SubscribeAsync(FeedViewer viewer)
    {
        var subscriber = new RecordingFeedSubscriber();
        await hub.SubscribeAsync(fixture.WallId, viewer, subscriber);
        return subscriber;
    }
}
