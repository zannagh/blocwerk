// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>What a removal leaves behind: the hashes, and the news for the pages and devices.</summary>
internal sealed partial class WallPhotoEraser
{
    private const string FeedSite = "earlier-photo-removed";

    /// <summary>Keeps the hashes, and tells everybody who has the wall open that its photos changed.</summary>
    /// <param name="logger">For the feed's own trouble.</param>
    /// <returns>A task.</returns>
    public async Task RecordAsync(ILogger logger)
    {
        var known = (await db.WallRemovedPhotos.IgnoreQueryFilters().Where(p => p.WallId == wallId).Select(p => p.PhotoSha256).ToListAsync(ct))
            .Select(h => ContentHash.ToHex(h)!).ToHashSet(StringComparer.Ordinal);
        db.WallRemovedPhotos.AddRange(Removed.Where(s => !known.Contains(s)).Select(s => new WallRemovedPhoto
        {
            WallId = wallId,
            PhotoSha256 = ContentHash.FromHex(s)!,
            RemovedAt = At,
            RemovedByUserId = db.CurrentUserId,
        }));
        var generation = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.CurrentGeneration).FirstAsync(ct);
        await FeedBulkWrite.AppendAsync(
            db,
            FeedSite,
            [FeedBulkRows.Manifest(wallId, FeedAudience.Wall, actor: null), FeedBulkRows.WallUpdated(wallId, generation, FeedAudience.Wall, actor: null)],
            logger);
    }
}
