// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Live;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The grade and its votes, live from the section's feed: another person's vote, a decision or a change of the boulder
/// reads the page again. The comments and the grade discussion follow the same feed by themselves.
/// </summary>
public partial class SectionBoulderPage
{
    private static readonly IReadOnlySet<string> LiveKinds = new HashSet<string>
    {
        FeedKinds.BoulderStats, FeedKinds.BoulderChanged, FeedKinds.BoulderDeleted,
    };

    private LeafFeed? feed;
    private (Guid Section, Guid Boulder)? followed;

    [Inject]
    private IServiceProvider Services { get; set; } = null!;

    // Before the page's parts are drawn, so their reads come after the subscription.
    private async Task FollowAsync()
    {
        if (detail is null || followed == (detail.SectionId, BoulderId)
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
        await ReloadAsync();
        await (votes?.ReloadAsync() ?? Task.CompletedTask);
        StateHasChanged();
    }
}
