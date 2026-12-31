// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Feed;

/// <summary>
/// The live feed's half of blocking (<see cref="UserBlock"/>): the hub hydrates through a context without a session
/// user, so the Blocked query filter cannot narrow it. A blocked person's comments, clips and activity rows are kept from
/// everyone who blocked them here instead. The blocks are read with each batch, so a block or unblock counts for every
/// delivery after it, without subscribing again.
/// </summary>
public static class FeedBlocks
{
    private static readonly HashSet<string> Personal = new(StringComparer.Ordinal)
    {
        FeedKinds.ActivityAdded, FeedKinds.ActivityRemoved, FeedKinds.CommentAdded, FeedKinds.VideoAdded,
        FeedKinds.DiscussionChanged,
    };

    /// <summary>
    /// False for a personal row of someone <paramref name="viewer"/> blocked. Not for a gym section's reader: there a blocked
    /// person who does not share their info stays listed under a made-up name, and a missing signal would tell whose it is.
    /// The signal itself names nobody.
    /// </summary>
    public static bool Allows(FeedViewer viewer, WallChange row, FeedHydrated hydrated) =>
        viewer.IsSectionReader || !Personal.Contains(row.Kind) || viewer.UserId is not { } user || row.ActorUserId is not { } person
        || !hydrated.Blocks.Contains((user, person));

    /// <summary>The blocks of the people of <paramref name="rows"/>, as (blocker, blocked) pairs.</summary>
    internal static async Task<IReadOnlySet<(Guid Blocker, Guid Blocked)>> LoadAsync(
        BlocwerkDbContext db, IReadOnlyList<WallChange> rows, CancellationToken ct)
    {
        var people = rows.Where(r => Personal.Contains(r.Kind) && r.ActorUserId is not null)
            .Select(r => r.ActorUserId!.Value).Distinct().ToList();
        if (people.Count == 0)
        {
            return new HashSet<(Guid, Guid)>();
        }

        var blocks = await db.UserBlocks.AsNoTracking()
            .Where(b => people.Contains(b.BlockedId))
            .Select(b => new { b.BlockerId, b.BlockedId })
            .ToListAsync(ct);
        return blocks.Select(b => (b.BlockerId, b.BlockedId)).ToHashSet();
    }
}
