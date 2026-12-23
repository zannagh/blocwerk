// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.State;

/// <summary>What the components are told, and when: at once, or when the circuit's browser is back.</summary>
public sealed partial class WallCacheState
{
    private readonly AwayHold hold = new();

    private void OnPresenceChanged(bool isAway)
    {
        if (isAway)
        {
            hold.Leave();
            return;
        }

        // Told off the circuit's dispatcher, like every other raise, so the returning connection does not wait for the reloads.
        if (hold.Return())
        {
            _ = Task.Run(() => hold.HandOut(TellKept));
        }
    }

    private void TellKept(AwayNews news)
    {
        foreach (var change in news.Changes)
        {
            Tell(change);
        }

        foreach (var wallId in news.Viewers)
        {
            TellEach(ViewerChanged, wallId);
        }

        foreach (var delivery in news.Deliveries)
        {
            TellEach(FeedDelivered, delivery);
        }
    }

    private void Raise(WallCacheChange change)
    {
        if (!hold.Keep(change))
        {
            Tell(change);
        }
    }

    private void Tell(WallCacheChange change) => TellEach(Changed, change);

    // One handler at a time, so a component that throws (a disposed page, a bug) costs only its own reload.
    private void TellEach<T>(Action<T>? handlers, T news)
    {
        foreach (var handler in handlers?.GetInvocationList() ?? [])
        {
            try
            {
                ((Action<T>)handler)(news);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "A wall cache handler threw on {News}", news);
            }
        }
    }
}
