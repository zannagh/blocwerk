// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>The people of the page: who they are to this visit, and what makes an open page read again.</summary>
public sealed partial class PublicGuestReader
{
    // The names each wall was given. Pages render on the server's side of one connection, so they keep them together.
    private readonly ConcurrentDictionary<Guid, GuestVisit> visits = new();

    /// <summary>Gets the visit of every wall, for a test that hands in its own.</summary>
    internal GuestVisit? Visit { get; init; }

    /// <summary>Gets what gives the made-up names around a wall.</summary>
    internal GuestNameParts NameParts { get; } = nameParts ?? GuestNameParts.OfThisRun;

    /// <summary>The names one wall was given on this connection; another wall gives the same person another one.</summary>
    /// <param name="wallId">The wall.</param>
    /// <returns>The visit.</returns>
    internal GuestVisit VisitOf(Guid wallId) => Visit ?? visits.GetOrAdd(wallId, _ => new GuestVisit());

    // What is behind the open page, so that it notices when some of it goes.
    private GuestShownRows wallRows = new();
    private GuestShownRows boulderRows = new();

    // A reported boulder waits for the decision, and a guest reads on which day a boulder was made, not when.
    private async Task HoldBackAsync(Wall wall, HashSet<Guid> ids, CancellationToken ct)
    {
        await using var db = root.CreateDbContext();
        ids.ExceptWith(await GuestReports.BouldersAsync(db, wall.Id, ct));
        wall.Boulders = wall.Boulders.Where(b => ids.Contains(b.Id)).OrderBy(b => b.CreatedAt).ToList();
        foreach (var b in wall.Boulders)
        {
            b.CreatedAt = Day(b.CreatedAt);
            b.PublishedAt = b.PublishedAt is { } published ? Day(published) : null;
        }

        static DateTimeOffset Day(DateTimeOffset at) => new(at.UtcDateTime.Date, TimeSpan.Zero);
    }

    internal static async Task<IReadOnlyList<PublicLeaderboardEntry>> BoardAsync(BlocwerkDbContext db, Guid wallId, GuestCast cast, CancellationToken ct)
    {
        var identities = cast.Named.Concat(cast.MadeUp).ToDictionary(id => id, id => new VisitorIdentity(cast.Of(id)!.Name, cast.Of(id)!.MadeUp, null));
        return PublicLeaderboard.For(await ProgressionService.VisitorBoardAsync(db, wallId, identities.Keys, ct), identities);
    }

    private async Task<int> GoneAsync(CancellationToken ct)
    {
        await using var db = root.CreateDbContext();
        return await wallRows.GoneAsync(db, ct) + await boulderRows.GoneAsync(db, ct);
    }

    private async Task<GuestWallState> StateAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = root.CreateDbContext();
        var credits = await PublicSetterCredits.LoadAsync(db, wallId, ct);
        await using var open = reads.CreateDbContext();
        return new GuestWallState(
            credits,
            await GuestPeopleQueries.LoadAsync(db, wallId, viewer, ct),
            [.. credits.Reported],
            await PublicWalls.ShowsLeaderboardAsync(open, wallId, ct));
    }
}
