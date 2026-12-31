// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Feed;

/// <summary>
/// The live feed's half of hiding accounts (<see cref="Access.HiddenAccountList"/>): a hidden account's ticks, comments,
/// clips and membership are delivered to that account alone. Its other changes (a boulder it set) still arrive, since
/// every device must learn them, with a byline naming nobody.
/// </summary>
public static class FeedHiddenAccounts
{
    private static readonly HashSet<string> Personal = new(StringComparer.Ordinal)
    {
        FeedKinds.ActivityAdded, FeedKinds.ActivityRemoved, FeedKinds.CommentAdded, FeedKinds.VideoAdded,
        FeedKinds.MemberChanged, FeedKinds.DiscussionChanged,
    };

    /// <summary>The hidden accounts among the people of <paramref name="rows"/>.</summary>
    internal static async Task<IReadOnlySet<Guid>> LoadAsync(BlocwerkDbContext db, IReadOnlyList<WallChange> rows, CancellationToken ct)
    {
        var people = rows.Where(r => Personal.Contains(r.Kind)).Select(PersonOf).OfType<Guid>().Distinct().ToList();
        if (db.HidesNobody || people.Count == 0)
        {
            return new HashSet<Guid>();
        }

        return (await db.HiddenUserIds().Where(id => people.Contains(id)).ToListAsync(ct)).ToHashSet();
    }

    /// <summary>False for a hidden account's personal row going to anybody else.</summary>
    public static bool Allows(FeedViewer viewer, WallChange row, FeedHydrated hydrated) =>
        !Personal.Contains(row.Kind) || PersonOf(row) is not { } person
        || !hydrated.Hidden.Contains(person) || viewer.UserId == person;

    private static Guid? PersonOf(WallChange row) => row.Kind == FeedKinds.MemberChanged ? row.EntityId : row.ActorUserId;
}
