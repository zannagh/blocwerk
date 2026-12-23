// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Geometry.View3D;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// <see cref="IPhotoShapeReader"/> over <see cref="PanelPhotoInfoLoader"/>: a photo's first bytes are read once and its
/// size is then kept in the <see cref="Wall3DViewCache"/>, so a page view never reads a photo.
/// </summary>
public sealed class PhotoShapeReader(IDbContextFactory<BlocwerkDbContext> dbContextFactory, Wall3DViewCache cache) : IPhotoShapeReader
{
    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, double>> AspectsAsync(
        Guid wallId, IReadOnlyCollection<Guid> panelIds, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        return await ReadAsync(db, wallId, panelIds, cache, ct);
    }

    /// <summary><see cref="AspectsAsync"/> on the caller's context.</summary>
    internal static async Task<IReadOnlyDictionary<Guid, double>> ReadAsync(
        BlocwerkDbContext db, Guid wallId, IReadOnlyCollection<Guid> panelIds, Wall3DViewCache? cache, CancellationToken ct)
    {
        var keys = panelIds.Count == 0 ? [new Wall3DPhotoKey(null, 0)] : panelIds.Select(id => new Wall3DPhotoKey(id, 0));
        var photos = await PanelPhotoInfoLoader.LoadAsync(db, wallId, keys, cache, ct);
        return photos.ToDictionary(p => p.Key.PanelId ?? wallId, p => p.Value.ShownAspect);
    }
}
