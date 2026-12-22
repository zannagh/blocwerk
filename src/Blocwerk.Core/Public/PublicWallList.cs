// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// The list of public walls, for anyone. It is its own query on a public-only context (never the caller's wall list with
/// public walls merged in), so a private wall cannot be in it, on a page boundary or anywhere else, and with the instance
/// switch off it is empty.
/// </summary>
/// <param name="publicReads">Makes the public-only context the list is read on.</param>
public sealed class PublicWallList(PublicOnlyDbContextFactory publicReads)
{
    /// <summary>The walls on one page; a larger <c>limit</c> is cut to this.</summary>
    public const int MaxPageSize = 50;

    /// <summary>The page size when none is asked for.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>The last page served (zero-based): the list is not a way to walk every wall of a large instance.</summary>
    public const int MaxPage = 19;

    /// <summary>One page of the public walls, by name.</summary>
    /// <param name="page">The zero-based page; outside 0..<see cref="MaxPage"/> it is clamped.</param>
    /// <param name="limit">The page size; outside 1..<see cref="MaxPageSize"/> it is clamped.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The page.</returns>
    public async Task<PublicWallListPage> PageAsync(int page, int limit, CancellationToken ct = default)
    {
        page = Math.Clamp(page, 0, MaxPage);
        limit = Math.Clamp(limit, 1, MaxPageSize);
        await using var db = publicReads.CreateDbContext();

        // One more than the page, to know whether another follows; it is read through the same filter as the rest.
        // Never the demo wall (it is read through its share link, and is not made public; this holds if one is flagged
        // anyway). The cover is the live centre photo, the one the asset route serves.
        var rows = await db.Walls.OnlyPublic().Where(w => !w.IsDemo).AsNoTracking()
            .OrderBy(w => w.Name).ThenBy(w => w.Id)
            .Skip(page * limit).Take(limit + 1)
            .Select(w => new { w.Id, w.Name })
            .ToListAsync(ct);
        var covers = await CoverPhotoShas.ReadAsync(db, db.Walls, [.. rows.Take(limit).Select(w => w.Id)], ct);
        var walls = rows.Take(limit).Select(w => new PublicWallListItem(w.Id, w.Name, covers.GetValueOrDefault(w.Id))).ToList();
        return new PublicWallListPage(walls, rows.Count > limit && page < MaxPage ? page + 1 : null);
    }
}
