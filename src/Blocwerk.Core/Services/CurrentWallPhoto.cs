// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.PanelCrop;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// The photo a wall's page shows now: its live centre panel's. Null means the wall has no live centre panel, and the wall
/// row's own photo stands (as in <see cref="CoverPhotoShas"/>). The caller has checked the reader's access to the wall.
/// </summary>
internal static class CurrentWallPhoto
{
    /// <summary>The photo's metadata, without its bytes.</summary>
    /// <param name="db">The context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The tag, or null without a live centre panel.</returns>
    public static async Task<WallPhotoTag?> TagAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        var row = await Centre(db, wallId)
            .Select(p => new { p.Photo!.Length, p.PhotoContentType, p.Generation, p.PhotoRevision, p.PhotoSha256 })
            .FirstOrDefaultAsync(ct);
        return row is null
            ? null
            : new WallPhotoTag(
                row.Length,
                row.PhotoContentType,
                PanelPhotoVersion.Of(row.Generation, row.PhotoRevision),
                IsArchived: false,
                ContentHash.ToHex(row.PhotoSha256));
    }

    /// <summary>The photo's bytes.</summary>
    /// <param name="db">The context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The photo, or null without a live centre panel.</returns>
    public static async Task<WallPhoto?> ReadAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        var row = await Centre(db, wallId).Select(p => new { p.Photo, p.PhotoContentType }).FirstOrDefaultAsync(ct);
        return row is null ? null : new WallPhoto(row.Photo!, row.PhotoContentType);
    }

    /// <summary>The live centre panel, whose photo it is.</summary>
    /// <param name="db">The context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The panel's id, or null without a live centre panel.</returns>
    public static Task<Guid?> PanelIdAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default) =>
        Centre(db, wallId).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);

    private static IQueryable<WallPanel> Centre(BlocwerkDbContext db, Guid wallId) => db.WallPanels.AsNoTracking()
        .Where(p => p.WallId == wallId && p.Col == 0 && p.Row == 0 && p.Photo != null)
        .OrderByDescending(p => p.Generation).ThenBy(p => p.Id);
}
