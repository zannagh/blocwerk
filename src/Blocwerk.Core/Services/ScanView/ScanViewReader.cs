// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.Json;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView;

/// <summary>Builds the <see cref="ScanViewDocument"/> from the rows. Access is the caller's job.</summary>
internal static class ScanViewReader
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<ScanViewDocument?> ReadAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct, bool wholeTilesOnly = false)
    {
        var mesh = await MeshAsync(db, wallId, ct);
        var panels = await PanelsAsync(db, wallId, mesh?.ModelId, ct, wholeTilesOnly);
        if (mesh is { } live)
        {
            panels = await ScanViewFaceNormals.AddAsync(db, live.ModelId, panels, ct);
        }

        return panels.Count == 0 ? null : new ScanViewDocument(1, wallId, panels, mesh?.Mesh);
    }

    /// <summary>The wall's live mesh with its files, or null (the 3D view's photo-real mode).</summary>
    public static async Task<ScanViewMesh?> ReadMeshAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        (await MeshAsync(db, wallId, ct))?.Mesh;

    /// <summary>
    /// Each live panel with the zoom made for exactly the photo it shows, or else for the original it was cropped from
    /// (then with the crop rectangle, so the tiles and the camera are read through it). Matched by the photo's hash, not
    /// by the panel row: an undo shows an earlier photo again on a new row, and its tiles come back with it.
    /// </summary>
    internal static async Task<List<(Guid PanelId, WallScanZoom Zoom, double[]? Crop, byte[] Shown)>> LiveZoomsAsync(
        BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var shown = await ShownAsync(db, wallId, ct);
        var stored = await db.WallScanZooms.AsNoTracking()
            .Where(z => z.Panel.WallId == wallId && (z.Panel.PhotoSha256 == z.PhotoSha256
                || db.WallPanelCrops.Any(c => c.WallPanelId == z.PanelId && c.OriginalPhotoSha256 == z.PhotoSha256)))
            .ToListAsync(ct);
        return shown
            .Select(p => (Panel: p, Exact: Newest(stored, p.Sha), Original: Newest(stored, p.OriginalSha)))
            .Where(p => p.Exact is not null || p.Original is not null)
            .Select(p => (p.Panel.PanelId, Zoom: (p.Exact ?? p.Original)!, Crop: p.Exact is null ? p.Panel.Crop : null, Shown: p.Panel.Sha))
            .ToList();
    }

    private static async Task<List<ScanViewPanel>> PanelsAsync(
        BlocwerkDbContext db, Guid wallId, Guid? modelId, CancellationToken ct, bool wholeTilesOnly)
    {
        var zooms = await LiveZoomsAsync(db, wallId, ct);
        var ids = zooms.Select(z => z.Zoom.Id).ToList();
        var tiles = (await db.WallScanFiles.AsNoTracking()
                .Where(f => f.Kind == WallScanFileKind.Tile && f.ZoomId != null && ids.Contains(f.ZoomId.Value) && f.Sha256 != null)
                .ToListAsync(ct))
            .ToLookup(f => f.ZoomId!.Value);
        return zooms
            .Select(p => (p.PanelId, p.Zoom, p.Crop, p.Shown, Tiles: tiles[p.Zoom.Id].Where(t => !wholeTilesOnly || PublicScanTiles.Fits(t, p.Zoom, p.Crop)).ToList()))
            .Where(p => p.Tiles.Count > 0)
            .Select(p => new ScanViewPanel(
                p.PanelId,
                ContentHash.ToHex(p.Zoom.PhotoSha256)!,
                p.Zoom.Width,
                p.Zoom.Height,
                p.Zoom.TileSize,
                [p.Zoom.FadeFrom, p.Zoom.FadeTo],
                Levels(p.Tiles),
                modelId is not null && p.Zoom.GeometryModelId == modelId ? Camera(p.Zoom.CameraJson) : null,
                p.Crop,
                ContentHash.ToHex(p.Shown)))
            .ToList();
    }

    /// <summary>The live panels with a photo, each with its crop's original and rectangle when it is cropped.</summary>
    private static async Task<List<ScanViewShownPhoto>> ShownAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var live = await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct);
        var rows = await db.WallPanels.AsNoTracking()
            .Where(p => live.Contains(p.Id) && p.PhotoSha256 != null)
            .OrderBy(p => p.Id)
            .Select(p => new
            {
                p.Id,
                p.PhotoSha256,
                Crop = db.WallPanelCrops.Where(c => c.WallPanelId == p.Id)
                    .Select(c => new { c.OriginalPhotoSha256, c.Left, c.Top, c.Width, c.Height }).FirstOrDefault(),
            })
            .ToListAsync(ct);
        return rows.Select(p => new ScanViewShownPhoto(
                p.Id,
                p.PhotoSha256!,
                p.Crop?.OriginalPhotoSha256,
                p.Crop is { } c ? [c.Left, c.Top, c.Width, c.Height] : null))
            .ToList();
    }

    private static WallScanZoom? Newest(List<WallScanZoom> stored, byte[]? sha) => sha is null
        ? null
        : stored.Where(z => ContentHash.Same(z.PhotoSha256, sha))
            .OrderByDescending(z => z.CreatedAt).ThenBy(z => ScanViewLiveMesh.IdOrder(z.Id), StringComparer.Ordinal).FirstOrDefault();

    private static Dictionary<string, IReadOnlyDictionary<string, string>> Levels(IEnumerable<WallScanFile> tiles) =>
        tiles.GroupBy(t => t.Level).OrderBy(g => g.Key).ToDictionary(
            g => Text(g.Key),
            g => (IReadOnlyDictionary<string, string>)g.OrderBy(t => t.Row).ThenBy(t => t.Col)
                .ToDictionary(t => $"{Text(t.Col)}_{Text(t.Row)}", t => ContentHash.ToHex(t.Sha256)!));

    private static async Task<(Guid ModelId, ScanViewMesh Mesh)?> MeshAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var id = await ScanViewLiveMesh.IdAsync(db, wallId, ct);
        var mesh = id is null ? null : await db.WallScanMeshes.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (mesh is null)
        {
            return null;
        }

        var files = await db.WallScanFiles.AsNoTracking().Where(f => f.MeshId == mesh.Id).OrderBy(f => f.Col).ToListAsync(ct);
        var texture = files.FirstOrDefault(f => f.Kind == WallScanFileKind.MeshTexture && f.Sha256 is not null);
        var chunks = files.Where(f => f.Kind == WallScanFileKind.MeshChunk && f.Sha256 is not null).Select(Chunk).OfType<ScanViewChunk>().ToList();
        return texture is null || chunks.Count == 0
            ? null
            : (mesh.GeometryModelId, new ScanViewMesh(ContentHash.ToHex(texture.Sha256)!, mesh.TextureWidth, mesh.TextureHeight, chunks));
    }

    private static ScanViewChunk? Chunk(WallScanFile file) =>
        file.BoxJson is { } json && JsonSerializer.Deserialize<double[]>(json, Json) is { Length: 6 } box
            ? new ScanViewChunk(ContentHash.ToHex(file.Sha256)!, file.SizeBytes, box[..3], box[3..])
            : null;

    // Without a usable face list the fit is unknown, and an outline that cannot be read could hide a bad face: no 3D then.
    private static ScanViewCamera? Camera(string? json) =>
        json is not null && JsonSerializer.Deserialize<ScanViewCamera>(json, Json) is { R.Length: 9, T.Length: 3, Faces: { } faces } camera
            && faces.All(f => f is { IsValid: true }) && faces.Any(f => f.Lens)
            ? camera
            : null;

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
}
