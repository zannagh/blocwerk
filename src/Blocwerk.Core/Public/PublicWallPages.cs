// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// Reads what the static pages for a visitor of a public wall show (<see cref="PublicWallView"/>,
/// <see cref="PublicBoulderView"/>). The wall, its holds and its boulders come from the <c>Public</c> documents built on a
/// public-only context, so a private wall, a wall in update mode, a draft or an archived boulder, and every wall while the
/// instance switch is off, answer null alike. People are named as one visit names them: each page load is a new visit.
/// </summary>
/// <param name="publicReads">Public-only contexts.</param>
/// <param name="people">Ordinary contexts, for setter credits and the visit's people (no viewer).</param>
/// <param name="visits">Issues the visit each page load is.</param>
public sealed class PublicWallPages(PublicOnlyDbContextFactory publicReads, RootDbContextFactory people, IVisitKeys visits)
{
    /// <summary>The wall's page, or null when the wall is not public now.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The view, or null.</returns>
    public async Task<PublicWallView?> WallAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = publicReads.CreateDbContext();
        if (await PublicDocumentBuilder.WallAsync(db, wallId, ct) is not { } wall
            || await BouldersAsync(db, wallId, ct) is not { } boulders)
        {
            return null;
        }

        return new PublicWallView(wall, boulders.OrderBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    /// <summary>The gym the wall is in, or null: a home wall, a hidden gym, and a wall that is not public now.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The gym, or null.</returns>
    public async Task<PublicWallGymView?> GymAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = publicReads.CreateDbContext();
        return await db.Gyms.Where(g => db.Walls.Any(w => w.Id == wallId && w.GymId == g.Id))
            .Select(g => new PublicWallGymView(g.Id, g.Name))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The boulder's page as a new visit, or null when the wall is not public now or the boulder is not on it.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="viewerId">A signed-in reader, whose blocks hold back comments and clips; null for nobody.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The view, or null.</returns>
    public async Task<PublicBoulderView?> BoulderAsync(Guid wallId, Guid boulderId, Guid? viewerId, CancellationToken ct = default)
    {
        await using var db = publicReads.CreateDbContext();
        if (await PublicDocumentBuilder.WallAsync(db, wallId, ct) is not { } wall
            || await BouldersAsync(db, wallId, ct) is not { } boulders
            || boulders.FirstOrDefault(b => b.Id == boulderId) is not { } boulder
            || await PublicDocumentBuilder.HoldsAsync(db, wallId, ct) is not { } holds)
        {
            return null;
        }

        var visit = visits.Issue(wallId);
        var key = visits.Open(visit, wallId) ?? throw new InvalidOperationException("A visit issued just now does not open.");
        await using var root = people.CreateDbContext();
        var identities = VisitorIdentities.Assign(key, await PublicPeople.OfWallAsync(root, wallId, ct));
        var comments = await PublicVisitContent.CommentsAsync(root, wallId, boulderId, identities, viewerId, ct);
        var videos = await PublicVisitContent.VideosAsync(root, boulderId, identities, viewerId, ct);
        return new PublicBoulderView(wall, boulder, holds.Holds, comments, videos, visit);
    }

    private async Task<IReadOnlyList<Contracts.Documents.BouldersDocumentBoulder>?> BouldersAsync(
        BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        PublicSetterCredits credits;
        await using (var root = people.CreateDbContext())
        {
            credits = await PublicSetterCredits.LoadAsync(root, wallId, ct);
        }

        return (await PublicDocumentBuilder.BouldersAsync(db, wallId, credits, ct))?.Boulders;
    }
}
