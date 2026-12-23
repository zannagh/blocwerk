// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Feed;

namespace Blocwerk.Web.State;

/// <summary>
/// One wall's feed while the browser is away. The events stay as they are: a list or a 3D view decides by them whether it
/// patches or really re-reads. Over <see cref="Limit"/> only the last event of each kind stays, with a
/// <c>wall.resync</c> behind them: everything on the wall is then read anew, once.
/// </summary>
internal sealed class KeptFeed(Guid wallId)
{
    /// <summary>How many events are kept one by one.</summary>
    public const int Limit = 200;

    private readonly List<FeedEnvelope> events = [];
    private readonly Dictionary<string, FeedEnvelope> lastOfKind = new(StringComparer.Ordinal);
    private FeedDelivery? lastEvents;
    private FeedDelivery? resync;
    private bool full;

    public Guid WallId => wallId;

    public void Add(FeedDelivery delivery)
    {
        if (delivery.Resync)
        {
            resync = delivery;
            return;
        }

        lastEvents = delivery;
        if (!full)
        {
            events.AddRange(delivery.Events);
            if (events.Count <= Limit)
            {
                return;
            }

            full = true;
            NoteKinds(events);
            events.Clear();
            return;
        }

        NoteKinds(delivery.Events);
    }

    /// <summary>What was kept: the events first, then the resync, which covers them.</summary>
    public IEnumerable<FeedDelivery> Deliveries()
    {
        if (lastEvents is { } last)
        {
            yield return last with { Events = full ? [.. lastOfKind.Values, ReadAnew(last.Cursor)] : [.. events] };
        }

        if (resync is { } all)
        {
            yield return all;
        }
    }

    private void NoteKinds(IEnumerable<FeedEnvelope> added)
    {
        foreach (var e in added)
        {
            lastOfKind[e.Kind] = e;
        }
    }

    private FeedEnvelope ReadAnew(FeedCursor at) =>
        new() { Cursor = at.ToString(), Kind = FeedKinds.WallResync, WallId = wallId, At = DateTimeOffset.UtcNow };
}
