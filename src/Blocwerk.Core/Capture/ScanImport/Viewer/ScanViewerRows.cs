// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>The rows of one viewer import: a photo's zoom with its tiles, and the mesh with its texture and pieces.</summary>
internal static class ScanViewerRows
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The zoom of <paramref name="photo"/> on <paramref name="panelId"/>, with its tiles stored.</summary>
    /// <param name="writer">Stores the files.</param>
    /// <param name="photo">The photo.</param>
    /// <param name="panelId">The staged panel that shows it.</param>
    /// <param name="modelId">The model the camera is in.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The zoom row and its file rows.</returns>
    public static async Task<List<object>> ZoomAsync(
        ScanViewerFileWriter writer, ScanViewerPhoto photo, Guid panelId, Guid modelId, CancellationToken ct)
    {
        var zoom = new WallScanZoom
        {
            PanelId = panelId,
            PhotoSha256 = ContentHash.FromHex(photo.PhotoSha256)!,
            GeometryModelId = modelId,
            Width = photo.Width,
            Height = photo.Height,
            TileSize = photo.Tile,
            FadeFrom = photo.Fade[0],
            FadeTo = photo.Fade[1],

            // As the pipeline wrote it, faces and their errors included: the reader decides where the lens may turn 3D.
            CameraJson = photo.Camera is null ? null : JsonSerializer.Serialize(photo.Camera, Json),
        };
        List<object> rows = [zoom];
        foreach (var (level, col, row, path) in ScanViewerFolder.Tiles(photo))
        {
            var file = await writer.WriteAsync(path, WallScanFileKind.Tile, "image/webp", ScanViewerChecks.MaxTileBytes, ct);
            (file.ZoomId, file.Level, file.Col, file.Row) = (zoom.Id, level, col, row);
            rows.Add(file);
        }

        return rows;
    }

    /// <summary>The mesh staged with <paramref name="sessionId"/>, with its texture and pieces stored.</summary>
    /// <param name="writer">Stores the files.</param>
    /// <param name="mesh">The mesh.</param>
    /// <param name="modelId">The model the pieces are in.</param>
    /// <param name="sessionId">The open update it waits for.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The mesh row and its file rows.</returns>
    public static async Task<List<object>> MeshAsync(
        ScanViewerFileWriter writer, ScanViewerMesh mesh, Guid modelId, Guid sessionId, CancellationToken ct)
    {
        var row = new WallScanMesh
        {
            GeometryModelId = modelId,
            UpdateSessionId = sessionId,
            TextureWidth = mesh.TextureWidth,
            TextureHeight = mesh.TextureHeight,
        };
        var texture = await writer.WriteAsync(mesh.Texture, WallScanFileKind.MeshTexture, "image/jpeg", ScanViewerChecks.MaxTextureBytes, ct);
        texture.MeshId = row.Id;
        List<object> rows = [row, texture];
        for (var i = 0; i < mesh.Chunks.Count; i++)
        {
            var chunk = mesh.Chunks[i];
            var file = await writer.WriteAsync(chunk.File, WallScanFileKind.MeshChunk, "application/octet-stream", ScanViewerChecks.MaxChunkBytes, ct);
            (file.MeshId, file.Col) = (row.Id, i);
            file.BoxJson = JsonSerializer.Serialize(chunk.Min.Concat(chunk.Max), Json);
            rows.Add(file);
        }

        return rows;
    }
}
