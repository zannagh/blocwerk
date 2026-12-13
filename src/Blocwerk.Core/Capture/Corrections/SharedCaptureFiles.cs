// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>
/// A corrected model version shares its texture and photo-real files with the model it was derived from, and a demo copy
/// shares a wall's textures, photo-real files and scan view files. Whoever replaces one model's or one scan view's files
/// (a new texture set, a retrained photo-real view, a new zoom or mesh) deletes only what no other row still points at.
/// </summary>
public static class SharedCaptureFiles
{
    /// <summary>Every stored texture and photo-real file name some row still references.</summary>
    /// <param name="db">A context (after the replacement was saved).</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The names.</returns>
    public static async Task<HashSet<string>> ReferencedAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var textures = await db.WallGeometryTextures.AsNoTracking()
            .Select(t => new[] { t.StoredPath, t.MaskStoredPath, t.SourceMapStoredPath })
            .ToListAsync(ct);
        var splats = await db.WallGeometrySplats.AsNoTracking().ToListAsync(ct);
        return textures.SelectMany(t => t)
            .Concat(splats.SelectMany(SplatLodLadder.Files))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Those of <paramref name="names"/> (scan view files) no scan view row still references.</summary>
    /// <param name="db">A context (after the replacement was saved, in its transaction).</param>
    /// <param name="names">The replaced rows' stored names.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The names that can be deleted.</returns>
    public static async Task<List<string>> UnreferencedScanFilesAsync(BlocwerkDbContext db, IReadOnlyCollection<string> names, CancellationToken ct)
    {
        if (names.Count == 0)
        {
            return [];
        }

        var kept = (await db.WallScanFiles.AsNoTracking().Where(f => names.Contains(f.StoredPath)).Select(f => f.StoredPath).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        return [.. names.Where(n => !kept.Contains(n)).Distinct(StringComparer.Ordinal)];
    }
}
