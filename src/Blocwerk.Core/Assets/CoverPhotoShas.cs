// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Assets;

/// <summary>
/// Which photo stands for a wall: the live centre panel's, as the wall's page shows it. The wall row's own photo
/// (<see cref="Wall.Photo"/>) counts only on a wall without a live centre panel.
/// </summary>
public static class CoverPhotoShas
{
    /// <summary>The cover photo's hash per wall; walls without one are left out.</summary>
    /// <param name="db">The context.</param>
    /// <param name="walls">The walls as the caller may read them.</param>
    /// <param name="wallIds">The walls asked for, already allowed for the reader.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Lowercase hex by wall.</returns>
    public static async Task<Dictionary<Guid, string>> ReadAsync(
        BlocwerkDbContext db, IQueryable<Wall> walls, IReadOnlyCollection<Guid> wallIds, CancellationToken ct)
    {
        var centres = await db.WallPanels.AsNoTracking()
            .Where(p => wallIds.Contains(p.WallId) && p.Col == 0 && p.Row == 0 && p.Photo != null)
            .Select(p => new { p.WallId, p.Generation, p.PhotoSha256 })
            .ToListAsync(ct);
        var photos = await walls.AsNoTracking()
            .Where(w => wallIds.Contains(w.Id) && w.Photo != null && w.PhotoSha256 != null)
            .Select(w => new { w.Id, w.PhotoSha256 })
            .ToListAsync(ct);

        // The newest live centre row ((WallId, Col, Row, Generation) is unique, so there is one). An unhashed newest row
        // gives no hash at all: never an older row's, which would be other bytes.
        var result = new Dictionary<Guid, string>();
        var withCentre = centres.Select(c => c.WallId).ToHashSet();
        foreach (var wall in centres.GroupBy(c => c.WallId))
        {
            if (ContentHash.ToHex(wall.MaxBy(c => c.Generation)!.PhotoSha256) is { } sha)
            {
                result[wall.Key] = sha;
            }
        }

        foreach (var photo in photos.Where(p => !withCentre.Contains(p.Id)))
        {
            result[photo.Id] = ContentHash.ToHex(photo.PhotoSha256)!;
        }

        return result;
    }
}
