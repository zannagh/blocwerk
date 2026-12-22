// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Assets;

/// <summary>
/// <see cref="IAssetHashReader"/> over the hash columns. Metadata projections only (never the bytes); the wall query
/// filter is bypassed because a hash grants nothing (the route gates), except for the generation photo, which goes
/// through the same gated tag read as its route.
/// </summary>
public sealed class AssetHashReader(IDbContextFactory<BlocwerkDbContext> dbContextFactory, IWallService wallService) : IAssetHashReader
{
    /// <inheritdoc/>
    public async Task<string?> WallPhotoAsync(Guid wallId, CancellationToken ct = default) =>
        (await WallPhotosAsync([wallId], ct)).GetValueOrDefault(wallId);

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, string>> WallPhotosAsync(IReadOnlyCollection<Guid> wallIds, CancellationToken ct = default)
    {
        if (wallIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        return await CoverPhotoShas.ReadAsync(db, db.Walls.IgnoreQueryFilters(), wallIds, ct);
    }

    /// <inheritdoc/>
    public async Task<string?> WallPhotoAtGenerationAsync(Guid wallId, string? shareToken, int generation) =>
        (await wallService.GetPhotoTagForGenerationAsync(wallId, shareToken, generation))?.Sha;

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, string>> PanelPhotosAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var rows = await db.WallPanels.AsNoTracking()
            .Where(p => p.WallId == wallId && p.Photo != null && p.PhotoSha256 != null)
            .Select(p => new { p.Id, p.PhotoSha256 })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Id, r => ContentHash.ToHex(r.PhotoSha256)!);
    }
}
