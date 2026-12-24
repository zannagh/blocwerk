// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Feed;

namespace Blocwerk.Web.State;

/// <summary>
/// Keeps what a circuit's components would be told while its browser is away. Every kept page of a wall used to reload at
/// the same moment when something changed on it, for nobody to see. News that arrives while the kept ones are handed out
/// joins the queue, so the order stays. Called from the writers' threads and the feed hub's loop.
/// </summary>
public sealed class AwayHold
{
    private readonly Lock gate = new();
    private readonly List<WallCacheChange> changes = [];
    private readonly List<Guid> viewers = [];
    private readonly List<KeptFeed> feeds = [];
    private bool away;
    private bool handingOut;

    /// <summary>True while news is kept: the browser is away, or what was kept is still being handed out.</summary>
    public bool IsKeeping
    {
        get
        {
            lock (gate)
            {
                return away || handingOut;
            }
        }
    }

    /// <summary>True when the change was kept; false when it is to be raised now.</summary>
    public bool Keep(WallCacheChange change) => Keep(() => Add(change));

    /// <inheritdoc cref="Keep(WallCacheChange)"/>
    public bool KeepViewer(Guid wallId) => Keep(() =>
    {
        if (!viewers.Contains(wallId))
        {
            viewers.Add(wallId);
        }
    });

    /// <inheritdoc cref="Keep(WallCacheChange)"/>
    public bool Keep(FeedDelivery delivery) => Keep(() => Add(delivery));

    /// <summary>Drops what was kept of a wall the circuit may no longer see.</summary>
    public void Forget(Guid wallId)
    {
        lock (gate)
        {
            changes.RemoveAll(c => c.Scope != WallCacheChangeScope.WallList && c.WallId == wallId);
            viewers.Remove(wallId);
            feeds.RemoveAll(f => f.WallId == wallId);
        }
    }

    public void Leave()
    {
        lock (gate)
        {
            away = true;
        }
    }

    /// <summary>The browser is back. True when the caller is to call <see cref="HandOut"/>; false when a round runs already.</summary>
    public bool Return()
    {
        lock (gate)
        {
            away = false;
            var start = !handingOut;
            handingOut = true;
            return start;
        }
    }

    /// <summary>Hands out what was kept, until nothing is left or the browser is away again.</summary>
    public void HandOut(Action<AwayNews> tell)
    {
        while (Take() is { } news)
        {
            tell(news);
        }
    }

    private bool Keep(Action add)
    {
        lock (gate)
        {
            if (!away && !handingOut)
            {
                return false;
            }

            add();
            return true;
        }
    }

    private AwayNews? Take()
    {
        lock (gate)
        {
            if (away || (changes.Count == 0 && viewers.Count == 0 && feeds.Count == 0))
            {
                handingOut = false;
                return null;
            }

            var news = new AwayNews([.. changes], [.. viewers], [.. feeds.SelectMany(f => f.Deliveries())]);
            changes.Clear();
            viewers.Clear();
            feeds.Clear();
            return news;
        }
    }

    // One reload per wall is enough on return: the whole wall covers its boulders, and stands for two of them.
    private void Add(WallCacheChange change)
    {
        var wall = WallCacheChange.OfWall(change.WallId);
        if (changes.Contains(change) || (change.Scope == WallCacheChangeScope.Boulder && changes.Contains(wall)))
        {
            return;
        }

        if (change.Scope != WallCacheChangeScope.WallList
            && changes.RemoveAll(c => c.Scope == WallCacheChangeScope.Boulder && c.WallId == change.WallId) > 0)
        {
            change = wall;
        }

        changes.Add(change);
    }

    private void Add(FeedDelivery delivery)
    {
        var feed = feeds.Find(f => f.WallId == delivery.WallId);
        if (feed is null)
        {
            feeds.Add(feed = new KeptFeed(delivery.WallId));
        }

        feed.Add(delivery);
    }
}
