// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture;

/// <summary>Storing a model's texture set: the swap of its rows and the deleting of the files that go.</summary>
public sealed partial class WallCaptureProcessor
{
    /// <summary>
    /// Swaps the model's texture set in one transaction holding the wall row (PostgreSQL), so a demo copy that read the old
    /// rows commits its own first; the old files no row names go after the commit (the new ones were written before).
    /// </summary>
    private async Task ReplaceTexturesAsync(Guid modelId, List<WallGeometryTexture> rows, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        List<WallGeometryTexture> old;
        HashSet<string> shared;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await WallVersionLock.TakeForModelAsync(db, modelId, ct);

            // Tracked, so the new rows' model navigation is fixed up and the feed writes this wall's wall.manifest.
            await db.WallGeometryModels.FindAsync([modelId], ct);
            old = await db.WallGeometryTextures.Where(t => t.GeometryModelId == modelId).ToListAsync(ct);
            db.WallGeometryTextures.RemoveRange(old);
            db.WallGeometryTextures.AddRange(rows);
            await db.SaveChangesAsync(ct);
            shared = await Corrections.SharedCaptureFiles.ReferencedAsync(db, ct);
            await transaction.CommitAsync(ct);
        }

        DeleteTextureFiles(old, shared);
    }

    /// <summary>Deletes the textures' files, except those still in <paramref name="shared"/> (a corrected model version's).</summary>
    private void DeleteTextureFiles(IEnumerable<WallGeometryTexture> textures, IReadOnlySet<string>? shared = null)
    {
        var names = textures.SelectMany(t => new[] { t.StoredPath, t.MaskStoredPath, t.SourceMapStoredPath }).OfType<string>();
        foreach (var name in names.Where(n => shared?.Contains(n) != true))
        {
            files.Delete(name);
        }
    }
}
