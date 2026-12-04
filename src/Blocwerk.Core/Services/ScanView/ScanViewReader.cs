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

    public static async Task<ScanViewDocument?> ReadAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var mesh = await MeshAsync(db, wallId, ct);
        var panels = await PanelsAsync(db, wallId, mesh?.ModelId, ct);
        return panels.Count == 0 ? null : new ScanViewDocument(1, wallId, panels, mesh?.Mesh);
    }

    private static async Task<List<ScanViewPanel>> PanelsAsync(BlocwerkDbContext db, Guid wallId, Guid? modelId, CancellationToken ct)
    {
        var live = await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct);
        var zooms = await db.WallScanZooms.AsNoTracking()
            .Where(z => live.Contains(z.PanelId) && z.Panel.PhotoSha256 == z.PhotoSha256)
            .OrderBy(z => z.PanelId)
            .ToListAsync(ct);
        var ids = zooms.Select(z => z.Id).ToList();
        var tiles = (await db.WallScanFiles.AsNoTracking()
                .Where(f => f.Kind == WallScanFileKind.Tile && f.ZoomId != null && ids.Contains(f.ZoomId.Value) && f.Sha256 != null)
                .ToListAsync(ct))
            .ToLookup(f => f.ZoomId!.Value);
        return zooms.Where(z => tiles[z.Id].Any())
            .Select(z => new ScanViewPanel(
                z.PanelId,
                ContentHash.ToHex(z.PhotoSha256)!,
                z.Width,
                z.Height,
                z.TileSize,
                [z.FadeFrom, z.FadeTo],
                Levels(tiles[z.Id]),
                modelId is not null && z.GeometryModelId == modelId ? Camera(z.CameraJson) : null))
            .ToList();
    }

    private static Dictionary<string, IReadOnlyDictionary<string, string>> Levels(IEnumerable<WallScanFile> tiles) =>
        tiles.GroupBy(t => t.Level).OrderBy(g => g.Key).ToDictionary(
            g => Text(g.Key),
            g => (IReadOnlyDictionary<string, string>)g.OrderBy(t => t.Row).ThenBy(t => t.Col)
                .ToDictionary(t => $"{Text(t.Col)}_{Text(t.Row)}", t => ContentHash.ToHex(t.Sha256)!));

    private static async Task<(Guid ModelId, ScanViewMesh Mesh)?> MeshAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var mesh = await db.WallScanMeshes.AsNoTracking()
            .FirstOrDefaultAsync(m => m.GeometryModel.WallId == wallId && m.GeometryModel.IsActive && m.UpdateSessionId == null, ct);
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
