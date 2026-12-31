// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Grades;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Live;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The reading side, kept live: <c>discussion.changed</c> of the boulder reads the discussion again. What is typed lives in
/// this component, not in the rows, so a read never touches it.
/// </summary>
public sealed partial class GradeDiscussion : IDisposable
{
    // boulder.stats too: a dispute that lapses (a vote or log taken back) is closed by a bulk write, told only that way.
    private static readonly IReadOnlySet<string> Kinds = new HashSet<string>
    {
        FeedKinds.DiscussionChanged, FeedKinds.BoulderStats,
    };

    private LeafFeed? feed;
    private (Guid Wall, Guid Boulder)? followed;

    /// <summary>The wall whose feed to follow where <c>WallId</c> is not given: a gym's section.</summary>
    [Parameter]
    public Guid LiveWallId { get; set; }

    [Inject]
    private IServiceProvider Services { get; set; } = null!;

    // Typed and nowhere to send it: the round closed, or the reader may not write any more.
    private bool Stranded => !string.IsNullOrWhiteSpace(_draft) && !_threads.Any(t => t is { IsOpen: true, CanPost: true });

    public void Dispose() => feed?.Dispose();

    private void Follow()
    {
        var live = LiveWallId == Guid.Empty ? WallId : LiveWallId;
        if (followed == (live, BoulderId) || Blocks is not { Count: > 0 })
        {
            return;
        }

        followed = (live, BoulderId);
        feed?.Dispose();
        feed = live != Guid.Empty && Services.GetService(typeof(WallCacheState)) is WallCacheState cache
            ? LeafFeed.Open(cache, new LeafScope(live, BoulderId, Kinds), InvokeAsync, ApplyAsync, logger: Logger)
            : null;
    }

    private async Task ApplyAsync(LeafBatch batch)
    {
        await LoadAsync();
        StateHasChanged();
    }

    private async Task LoadAsync()
    {
        try
        {
            if (feed is { } live)
            {
                await live.LoadAsync(ReadAsync, found => _threads = found);
            }
            else
            {
                _threads = await ReadAsync();
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "The grade discussion of boulder {BoulderId} could not be read", BoulderId);
        }
    }

    private async Task<IReadOnlyList<GradeDisputeThread>> ReadAsync()
    {
        var found = new List<GradeDisputeThread>();
        foreach (var block in Blocks ?? [])
        {
            if (await Threads.GetAsync(BoulderId, block.Lap, _history.Contains(block.Lap)) is { } thread)
            {
                found.Add(thread);
            }
        }

        return found;
    }
}
