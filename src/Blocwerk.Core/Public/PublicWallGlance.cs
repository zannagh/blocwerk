// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Geometry.View3D;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// The people's part of a public wall for a reader without the interactive page (the app): what
/// <see cref="PublicGuestReader"/> shows on the wall page, read by the same queries. Every read is a visit of its own, so
/// the made-up names hold within one answer and are new in the next.
/// </summary>
/// <param name="People">The members who share and the latest activity.</param>
/// <param name="Leaderboard">The leaderboard, or null where the owner has not switched it on for visitors.</param>
/// <param name="View3D">Whether the wall's 3D page has something to show.</param>
public sealed record PublicWallGlance(
    PublicGuestPeople People, IReadOnlyList<PublicLeaderboardEntry>? Leaderboard, Wall3DViewStatus View3D)
{
    /// <summary>Reads the wall for one visit.</summary>
    /// <param name="reads">Public-only contexts, which decide whether the wall is public now.</param>
    /// <param name="root">Ordinary contexts, for the people.</param>
    /// <param name="parts">Which made-up names are given around the wall.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="viewerId">The signed-in visitor, whose blocks leave out members who share, or null.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The answer, or null when the wall is not public, also when it stopped being so during the read.</returns>
    public static async Task<PublicWallGlance?> ReadAsync(
        PublicOnlyDbContextFactory reads, RootDbContextFactory root, GuestNameParts parts, Guid wallId, Guid? viewerId, CancellationToken ct)
    {
        await using var open = reads.CreateDbContext();
        if (!(await PublicWalls.GrantAsync(open, wallId, ct)).IsGranted)
        {
            return null;
        }

        await using var db = root.CreateDbContext();
        var cast = new GuestVisit().Meet(await GuestPeopleQueries.LoadAsync(db, wallId, viewerId, ct), await parts.OfAsync(db, wallId, ct));
        var people = await PublicGuestPeople.LoadAsync(db, wallId, cast, new GuestShownRows(), ct);
        var board = await PublicWalls.ShowsLeaderboardAsync(open, wallId, ct)
            ? await PublicGuestReader.BoardAsync(db, wallId, cast, ct)
            : null;
        var json = await open.WallGeometryModels.AsNoTracking().Where(m => m.WallId == wallId && m.IsActive)
            .Select(m => m.Json).FirstOrDefaultAsync(ct);
        var glance = new PublicWallGlance(people, board, PublicGuestReader.ModelOf(json).Status);
        return (await PublicWalls.GrantAsync(open, wallId, ct)).IsGranted ? glance : null;
    }

    /// <summary>Reads one boulder's comments, clips and activity for one visit.</summary>
    /// <param name="reads">Public-only contexts, which decide whether the wall is public now.</param>
    /// <param name="root">Ordinary contexts, for the people.</param>
    /// <param name="parts">Which made-up names are given around the wall.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="viewerId">The signed-in visitor, whose blocks leave out members who share, or null.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The content, or null when the boulder is not one a visitor may see.</returns>
    public static async Task<PublicGuestBoulder?> BoulderAsync(
        PublicOnlyDbContextFactory reads, RootDbContextFactory root, GuestNameParts parts, Guid wallId, Guid boulderId, Guid? viewerId, CancellationToken ct)
    {
        await using var open = reads.CreateDbContext();
        if (!(await PublicWalls.GrantAsync(open, wallId, ct)).IsGranted
            || !await open.Boulders.AnyAsync(b => b.Id == boulderId && b.WallId == wallId, ct))
        {
            return null;
        }

        await using var db = root.CreateDbContext();
        if ((await GuestReports.BouldersAsync(db, wallId, ct)).Contains(boulderId))
        {
            return null;
        }

        var cast = new GuestVisit().Meet(await GuestPeopleQueries.LoadAsync(db, wallId, viewerId, ct), await parts.OfAsync(db, wallId, ct));
        var content = await PublicGuestBoulder.LoadAsync(db, wallId, boulderId, cast, new GuestShownRows(), ct);
        return (await PublicWalls.GrantAsync(open, wallId, ct)).IsGranted ? content : null;
    }
}
