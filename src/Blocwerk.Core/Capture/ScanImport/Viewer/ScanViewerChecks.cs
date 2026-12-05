// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Services.ScanView;

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>The checks of a <see cref="ScanViewerFolder"/>: every value and every named file, before anything is stored.</summary>
internal static class ScanViewerChecks
{
    /// <summary>The largest zoom tile the pipeline may write.</summary>
    public const long MaxTileBytes = 400_000;

    /// <summary>The largest mesh texture (one JPEG of at most 4096 px a side).</summary>
    public const long MaxTextureBytes = 32L * 1024 * 1024;

    /// <summary>The largest mesh piece: 65 535 vertices and at most a million triangles.</summary>
    public const long MaxChunkBytes = ChunkHeaderBytes + (ushort.MaxValue * 12L) + (3L * 1_000_000 * 2);

    /// <summary>The largest tile side, px.</summary>
    public const int MaxTile = 4096;

    /// <summary>The largest zoom a fade may reach.</summary>
    public const double MaxFade = 16;

    private const int ChunkHeaderBytes = 36;

    private static readonly int[] KnownLevels = [1, 2, 4];

    /// <summary>Checks the whole folder.</summary>
    /// <param name="folder">The folder.</param>
    public static void Check(ScanViewerFolder folder)
    {
        var photos = folder.Manifest.Photos;
        Require(photos.All(p => p is not null), "a photo is empty");
        Require(photos.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() == photos.Count, "a photo is listed twice");
        Require(photos.Select(p => (p.Col, p.Row)).Distinct().Count() == photos.Count, "two photos are on one panel");
        foreach (var photo in photos)
        {
            Check(folder, photo);
        }

        if (folder.Manifest.Mesh is { } mesh)
        {
            Check(folder, mesh);
        }
    }

    private static void Check(ScanViewerFolder folder, ScanViewerPhoto photo)
    {
        Require(photo.Name is { Length: > 0 } name && !name.Contains('/') && !name.Contains('\\') && name is not "." and not "..", "a photo has no usable name");
        Require(photo is { Col: >= 0, Row: >= 0 }, $"{photo.Name} has no panel position");
        Require(photo.PhotoSha256 is { Length: 64 } && ContentHash.FromHex(photo.PhotoSha256) is not null, $"{photo.Name} has no photo hash");
        Require(photo is { Width: > 0, Height: > 0, Tile: > 0 and <= MaxTile }, $"{photo.Name} has no usable size");
        Require(photo.Fade is { Length: 2 } fade && fade[0] >= 1 && fade[1] > fade[0] && fade[1] <= MaxFade, $"{photo.Name} has no usable fade");
        Require(photo.Camera is null || IsUsable(photo.Camera), $"{photo.Name} has a broken camera");
        Require(photo.Levels is { Count: > 0 } && photo.Levels.Values.All(cells => cells is not null && cells.All(c => c is not null)), $"{photo.Name} has no usable levels");
        var seen = new HashSet<(int, int, int)>();
        foreach (var (level, col, row, path) in ScanViewerFolder.Tiles(photo))
        {
            Require(KnownLevels.Contains(level), $"{path} is at an unknown level");
            Require(seen.Add((level, col, row)), $"{path} is listed twice");
            var span = photo.Tile / (double)level;
            Require(col * span < photo.Width && row * span < photo.Height, $"{path} lies outside the photo");
            var full = folder.Resolve(path);
            Require(new FileInfo(full).Length is > 0 and <= MaxTileBytes, $"{path} is empty or too large");
            Require(StartsWith(full, "RIFF"u8, 8, "WEBP"u8), $"{path} is not a WebP image");
        }

        Require(seen.Count > 0, $"{photo.Name} has no tiles");
    }

    /// <summary>
    /// The camera's numbers, and its faces when it lists them: an id, an error that is a measurement or null, and an outline
    /// of at least three points. A face over <see cref="ScanViewFace.MaxErrorPx"/> is kept as it is: the reader keeps the
    /// magnifier a photo there.
    /// </summary>
    private static bool IsUsable(ScanViewCamera camera) =>
        camera is { F: > 0, R.Length: 9, T.Length: 3 }
        && new[] { camera.F, camera.Cx, camera.Cy, camera.K1, camera.K2 }.Concat(camera.R).Concat(camera.T).All(double.IsFinite)
        && (camera.Faces is null || camera.Faces.All(IsUsable));

    private static bool IsUsable(ScanViewFace? face) =>
        face is { Id.Length: > 0, IsValid: true }
        && face.ErrorPx is null or (>= 0 and < double.PositiveInfinity)
        && face.Outline.All(p => p.All(double.IsFinite));

    private static void Check(ScanViewerFolder folder, ScanViewerMesh mesh)
    {
        Require(mesh is { TextureWidth: > 0, TextureHeight: > 0, Chunks.Count: > 0, Texture: not null }, "the mesh is empty");
        var texture = folder.Resolve(mesh.Texture!);
        Require(new FileInfo(texture).Length <= MaxTextureBytes, $"{mesh.Texture} is too large");
        Require(StartsWith(texture, [0xFF, 0xD8, 0xFF], 0, []), $"{mesh.Texture} is not a JPEG image");
        Require(mesh.Chunks.Select(c => c?.File).Distinct(StringComparer.Ordinal).Count() == mesh.Chunks.Count, "a mesh piece is listed twice");
        foreach (var chunk in mesh.Chunks)
        {
            Require(chunk is { File: not null }, "a mesh piece has no file");
            Require(chunk.Min is { Length: 3 } && chunk.Max is { Length: 3 } && chunk.Min.Concat(chunk.Max).All(double.IsFinite), $"{chunk.File} has no box");
            Require(chunk.Min.Zip(chunk.Max).All(p => p.First <= p.Second), $"{chunk.File} has an inside-out box");
            Require(IsWholeChunk(folder.Resolve(chunk.File!)), $"{chunk.File} is not a whole mesh piece");
        }
    }

    /// <summary>Whether the file is a BWM1 piece of exactly the length its header says.</summary>
    private static bool IsWholeChunk(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.BaseStream.Length < ChunkHeaderBytes || !reader.ReadBytes(4).AsSpan().SequenceEqual("BWM1"u8))
        {
            return false;
        }

        long vertices = reader.ReadUInt32(), indices = reader.ReadUInt32();
        return vertices is > 0 and <= ushort.MaxValue && indices > 0 && indices % 3 == 0
            && reader.BaseStream.Length == ChunkHeaderBytes + (vertices * 12) + (indices * 2)
            && reader.BaseStream.Length <= MaxChunkBytes;
    }

    /// <summary>Whether the file starts with <paramref name="head"/> and has <paramref name="tail"/> at <paramref name="at"/>.</summary>
    private static bool StartsWith(string path, ReadOnlySpan<byte> head, int at, ReadOnlySpan<byte> tail)
    {
        Span<byte> start = stackalloc byte[16];
        using var stream = File.OpenRead(path);
        var read = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        return read >= head.Length && read >= at + tail.Length
            && start[..head.Length].SequenceEqual(head) && start.Slice(at, tail.Length).SequenceEqual(tail);
    }

    private static void Require(bool ok, string problem) => ScanViewerFolder.Require(ok, problem);
}
