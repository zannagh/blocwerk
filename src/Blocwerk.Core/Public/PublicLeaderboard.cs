// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Core.Public;

/// <summary>
/// A wall's leaderboard for a visit: the members' rows with every person replaced by the visit's identity, so a score
/// stays where it is and the person behind it is named only if they agreed. No route serves it yet: a visitor sees the
/// leaderboard only when the wall's owner has switched stats on, which a later change adds.
/// </summary>
public static class PublicLeaderboard
{
    /// <summary>The rows for a visit, best score first, with the exact scores. A row whose person has no identity is left out.</summary>
    /// <param name="board">The members' board.</param>
    /// <param name="identities">The visit's identities (<see cref="VisitorIdentities.Assign"/>).</param>
    /// <returns>The rows, without user ids, volume or any time.</returns>
    public static IReadOnlyList<PublicLeaderboardEntry> For(
        IEnumerable<WallLeaderboardEntry> board, IReadOnlyDictionary<Guid, VisitorIdentity> identities) =>
        board.Where(e => identities.ContainsKey(e.UserId))
            .Select(e => (Entry: e, Identity: identities[e.UserId]))
            .OrderByDescending(x => x.Entry.Score)
            .ThenByDescending(x => x.Entry.HardestSendScore)

            // A tie is broken by the visit's name, which is new on every visit, never by anything that stays the same
            // (the order rows were written in, an id): a stable order among equals would tell the people apart.
            .ThenBy(x => x.Identity.Name, StringComparer.Ordinal)
            .Select(x => new PublicLeaderboardEntry(
                x.Identity.Name, x.Identity.Hidden, x.Identity.AvatarHandle, x.Entry.HardestSendGrade, x.Entry.HardestSendScore, x.Entry.Score))
            .ToList();
}
