// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Live;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The page's read, and the grade and its votes live from the section's feed: another person's vote, a decision or a change
/// of the boulder reads the page again. Every read goes through the feed, so only the latest one lands, and what arrives
/// while one runs is merged into the next. The comments and the grade discussion follow the same feed by themselves.
/// </summary>
public partial class SectionBoulderPage
{
    private static readonly IReadOnlySet<string> LiveKinds = new HashSet<string>
    {
        FeedKinds.BoulderStats, FeedKinds.BoulderChanged, FeedKinds.BoulderDeleted,
    };

    private LeafFeed? feed;
    private (Guid Section, Guid Boulder)? followed;
    private bool disposed;

    [Inject]
    private IServiceProvider Services { get; set; } = null!;

    // The feed of another boulder must not supersede the read of this one.
    private void Unfollow()
    {
        if (followed is { } old && old.Boulder != BoulderId)
        {
            feed?.Dispose();
            (feed, followed) = (null, null);
        }
    }

    // Before the page's parts are drawn, so their reads come after the subscription.
    private async Task FollowAsync()
    {
        if (disposed || detail is null || followed == (detail.SectionId, BoulderId)
            || Services.GetService(typeof(WallCacheState)) is not WallCacheState cache)
        {
            return;
        }

        followed = (detail.SectionId, BoulderId);
        feed?.Dispose();
        feed = LeafFeed.Open(cache, new LeafScope(detail.SectionId, BoulderId, LiveKinds), InvokeAsync, ApplyAsync, logger: Logger);
        await cache.EnsureFeedAsync(detail.SectionId);
    }

    private async Task ApplyAsync(LeafBatch batch)
    {
        await LoadPageAsync(withVotes: true);

        // Not before the first drawing: that one is made whole.
        if (!holdsFirstDrawing)
        {
            StateHasChanged();
        }
    }

    private Task ReloadAsync() => LoadPageAsync(withVotes: false);

    // The votes are read inside the load, so that no second read of them runs beside this one.
    private async Task LoadPageAsync(bool withVotes)
    {
        var asked = (GymId, BoulderId);
        async Task<SectionBoulderRead?> ReadAsync()
        {
            var read = await ReadPageAsync();
            if (withVotes)
            {
                await (votes?.ReloadAsync() ?? Task.CompletedTask);
            }

            return read;
        }

        void Commit(SectionBoulderRead? read)
        {
            if (read is not null && asked == (GymId, BoulderId))
            {
                (readerId, reads, rating, detail) = (read.ReaderId, read.Reads, read.Rating, read.Detail);
            }
        }

        if (feed is { } live)
        {
            await live.LoadAsync(ReadAsync, Commit);
        }
        else
        {
            Commit(await ReadAsync());
        }
    }

    private async Task<SectionBoulderRead?> ReadPageAsync()
    {
        var asked = (GymId, BoulderId);
        var found = await Boulders.GetAsync(BoulderId);
        if (asked != (GymId, BoulderId))
        {
            return null;
        }

        if (found?.GymId != GymId)
        {
            return new SectionBoulderRead(readerId, reads, rating, null);
        }

        var reader = await CurrentUser.GetCurrentUserAsync();
        var stars = await Feedback.GetRatingAsync(found.Boulder.Id);
        return new SectionBoulderRead(reader.Id, GradeReader.For(reader), stars, found);
    }
}
