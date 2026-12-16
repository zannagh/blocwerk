// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.ScanView;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The scan view: the wall's live scan mesh and, for each copied panel, the newest zoom made for exactly the photo it
/// shows, with their tiles and pieces, by reference (the same stored files, as <see cref="DemoModelCopy"/>). The zoom is
/// filed under the hash of the demo's cleaned photo, as the scan view finds a zoom by the photo it belongs to; a panel
/// whose photo did not come over, or whose zoom was made for an earlier photo or a crop's original, gets none. Who ran the
/// update a mesh came with stays behind. Who may see the imagery is decided where it is read, not here.
/// </summary>
internal static class DemoScanViewCopy
{
    /// <summary>Adds the scan view of <paramref name="sourceId"/> to the demo wall.</summary>
    /// <param name="db">The copy's context.</param>
    /// <param name="sourceId">The wall copied from.</param>
    /// <param name="panels">The copied panels.</param>
    /// <param name="model">The source and demo active model, or null when none was copied.</param>
    /// <param name="untextured">
    /// None of it: the mesh is textured from every photo, and each zoom is rendered from that mesh, so a photo the admin
    /// withheld could show through any of them.
    /// </param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes once the rows are added.</returns>
    public static async Task AddAsync(
        BlocwerkDbContext db,
        Guid sourceId,
        IReadOnlyDictionary<Guid, DemoPanel> panels,
        (Guid Source, Guid Demo)? model,
        bool untextured,
        CancellationToken ct)
    {
        if (untextured)
        {
            return;
        }

        if (model is { } m)
        {
            await AddMeshAsync(db, sourceId, m.Demo, ct);
        }

        var zooms = await db.WallScanZooms.AsNoTracking().Where(z => z.Panel.WallId == sourceId).ToListAsync(ct);
        foreach (var panel in panels.Values.Where(p => p.SourceSha is not null && p.DemoSha is not null))
        {
            var zoom = zooms.Where(z => ContentHash.Same(z.PhotoSha256, panel.SourceSha))
                .OrderByDescending(z => z.CreatedAt).ThenBy(z => ScanViewLiveMesh.IdOrder(z.Id), StringComparer.Ordinal)
                .FirstOrDefault();
            if (zoom is not null)
            {
                await AddZoomAsync(db, zoom, panel, model, ct);
            }
        }
    }

    private static async Task AddMeshAsync(BlocwerkDbContext db, Guid sourceId, Guid demoModelId, CancellationToken ct)
    {
        if (await ScanViewLiveMesh.IdAsync(db, sourceId, ct) is not { } meshId
            || await db.WallScanMeshes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == meshId, ct) is not { } mesh)
        {
            return;
        }

        var copy = new WallScanMesh { GeometryModelId = demoModelId, TextureWidth = mesh.TextureWidth, TextureHeight = mesh.TextureHeight };
        db.WallScanMeshes.Add(copy);
        await AddFilesAsync(db, f => f.MeshId == mesh.Id, null, copy.Id, ct);
    }

    private static async Task AddZoomAsync(
        BlocwerkDbContext db, WallScanZoom zoom, DemoPanel panel, (Guid Source, Guid Demo)? model, CancellationToken ct)
    {
        var copy = new WallScanZoom
        {
            PanelId = panel.Id,
            PhotoSha256 = panel.DemoSha!,
            GeometryModelId = model is { } m && zoom.GeometryModelId == m.Source ? m.Demo : null,
            Width = zoom.Width,
            Height = zoom.Height,
            TileSize = zoom.TileSize,
            FadeFrom = zoom.FadeFrom,
            FadeTo = zoom.FadeTo,
            CameraJson = zoom.CameraJson,
        };
        db.WallScanZooms.Add(copy);
        await AddFilesAsync(db, f => f.ZoomId == zoom.Id, copy.Id, null, ct);
    }

    private static async Task AddFilesAsync(
        BlocwerkDbContext db, System.Linq.Expressions.Expression<Func<WallScanFile, bool>> of, Guid? zoomId, Guid? meshId, CancellationToken ct)
    {
        foreach (var f in await db.WallScanFiles.AsNoTracking().Where(of).ToListAsync(ct))
        {
            db.WallScanFiles.Add(new WallScanFile
            {
                Kind = f.Kind,
                ZoomId = zoomId,
                MeshId = meshId,
                Level = f.Level,
                Col = f.Col,
                Row = f.Row,
                BoxJson = f.BoxJson,
                StoredPath = f.StoredPath,
                ContentType = f.ContentType,
                SizeBytes = f.SizeBytes,
                Sha256 = f.Sha256,
            });
        }
    }
}
