// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using Blocwerk.Core.Assets.Partition;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// Which made-up names are given around a wall: always the same third of the first names and half of the surnames of
/// <see cref="GuestNamePool"/>, chosen with a key of the server.
/// </summary>
/// <remarks>
/// The boards of one gym have one part, its sections another, and the home walls of one owner have one. The real names that no
/// made-up name may touch are those around all walls of a part, public or not, not only around the one that is read.
/// </remarks>
/// <param name="key">The server's key, the same across restarts, so that a part stays the same too.</param>
public sealed class GuestNameParts(ICachePartitionKey key)
{
    /// <summary>How many first names are given around a wall.</summary>
    internal const int FirstNames = 20;

    /// <summary>How many surnames are given around a wall.</summary>
    internal const int LastNames = 26;

    /// <summary>Gets the parts of a reader that was made without the server's key: they hold until the next restart.</summary>
    internal static GuestNameParts OfThisRun { get; } = new(new RunKey());

    /// <summary>The names for a wall or a gym's section.</summary>
    /// <param name="db">A context that sees the wall.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Its part of the pool.</returns>
    public async Task<GuestNamePart> OfAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.Id == wallId)
            .Select(w => new { w.Kind, w.GymId, w.OwnerId }).SingleOrDefaultAsync(ct);
        if (wall is null || wall.Kind == WallKind.Section)
        {
            // The people of a section are read for the whole gym already (GuestPeopleQueries.LoadSectionAsync).
            return Of($"section:{wall?.GymId ?? wallId:N}", new HashSet<string>());
        }

        var real = GuestVisit.KeysOf(await GuestPeopleQueries.NamesAroundAsync(db, wall.GymId, wall.OwnerId, ct));
        return Of(wall.GymId is { } gym ? $"gym:{gym:N}" : $"owner:{wall.OwnerId:N}", real);
    }

    /// <summary>The names for all walls that share a part.</summary>
    /// <param name="place">What they have in common.</param>
    /// <param name="real">The folded parts of the real names around them.</param>
    /// <returns>Their part of the pool.</returns>
    internal GuestNamePart Of(string place, IReadOnlySet<string> real) =>
        new(Choose(GuestNamePool.First, FirstNames, $"first:{place}"), Choose(GuestNamePool.Last, LastNames, $"last:{place}"), real);

    // Each name has a place of its own, so a name added to the pool later changes a part by one name at most.
    private List<string> Choose(IReadOnlyList<string> names, int count, string what) =>
        [.. names.OrderBy(n => Convert.ToHexString(HMACSHA256.HashData(key.Key, Encoding.UTF8.GetBytes($"guest-name:{what}:{n}"))), StringComparer.Ordinal).Take(count)];

    private sealed class RunKey : ICachePartitionKey
    {
        public byte[] Key { get; } = RandomNumberGenerator.GetBytes(32);
    }
}
