// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>
/// Writes a wall's scan view as a <see cref="ScanViewPackage"/> zip: the zoom each live panel shows (the newest made for
/// exactly its photo, as the viewer picks it) and the live mesh (<see cref="ScanViewLiveMesh"/>), with every file.
/// </summary>
internal static class ScanViewExporter
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Writes the package to <paramref name="target"/>; returns its manifest.</summary>
    /// <param name="db">A context.</param>
    /// <param name="files">The capture store the files are in.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="target">A writable stream for the zip.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The manifest written.</returns>
    /// <exception cref="UserFacingException">The wall shows no scan view.</exception>
    /// <exception cref="InvalidOperationException">A file is missing from the store.</exception>
    public static async Task<ScanViewPackage> WriteAsync(BlocwerkDbContext db, ICaptureFileStore files, Guid wallId, Stream target, CancellationToken ct)
    {
        var zooms = await LiveZoomsAsync(db, wallId, ct);
        var meshId = await ScanViewLiveMesh.IdAsync(db, wallId, ct);
        var mesh = meshId is null ? null : await db.WallScanMeshes.AsNoTracking().FirstAsync(m => m.Id == meshId, ct);
        if (zooms.Count == 0 && mesh is null)
        {
            throw new UserFacingException("This wall shows no scan view: there is nothing to export.");
        }

        var ownerIds = zooms.Select(z => z.Id).Append(mesh?.Id ?? Guid.Empty).ToList();
        var rows = (await db.WallScanFiles.AsNoTracking()
                .Where(f => (f.ZoomId != null && ownerIds.Contains(f.ZoomId.Value) && f.Sha256 != null) || (f.MeshId != null && ownerIds.Contains(f.MeshId.Value)))
                .ToListAsync(ct))
            .OrderBy(f => f.Kind).ThenBy(f => f.Level).ThenBy(f => f.Row).ThenBy(f => f.Col).ThenBy(f => f.Id)
            .ToList();
        using var zip = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true);
        var copied = new Dictionary<Guid, (string Sha, long Size)>();
        foreach (var row in rows)
        {
            copied[row.Id] = await CopyAsync(zip, files, row, ct);
        }

        ScanViewPackageFile File(WallScanFile f) => new(
            f.Id, f.Kind, f.Level, f.Col, f.Row, f.BoxJson, f.ContentType, copied[f.Id].Size, copied[f.Id].Sha, EntryOf(f));

        var packedMesh = mesh is null
            ? null
            : new ScanViewPackageMesh(mesh.Id, mesh.GeometryModelId, mesh.TextureWidth, mesh.TextureHeight, mesh.CreatedAt, rows.Where(f => f.MeshId == mesh.Id).Select(File).ToList());
        var packedZooms = zooms.Select(z => Zoom(z, rows.Where(f => f.ZoomId == z.Id).Select(File).ToList())).ToList();
        var package = new ScanViewPackage(ScanViewPackage.CurrentVersion, wallId, packedZooms, packedMesh);
        await using (var manifest = zip.CreateEntry(ScanViewPackage.ManifestEntry, CompressionLevel.Optimal).Open())
        {
            await JsonSerializer.SerializeAsync(manifest, package, Json, ct);
        }

        return package;
    }

    /// <summary>The entry a file's bytes are under.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The entry name.</returns>
    internal static string EntryOf(WallScanFile file) => $"files/{file.Id:N}{Path.GetExtension(file.StoredPath)}";

    private static async Task<List<WallScanZoom>> LiveZoomsAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var live = await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct);
        var shown = await db.WallPanels.AsNoTracking()
            .Where(p => live.Contains(p.Id) && p.PhotoSha256 != null)
            .Select(p => new { p.Id, p.PhotoSha256 })
            .ToListAsync(ct);
        var stored = await db.WallScanZooms.AsNoTracking()
            .Where(z => z.Panel.WallId == wallId && z.Panel.PhotoSha256 == z.PhotoSha256)
            .ToListAsync(ct);

        // By the photo's hash alone, as the viewer picks it: an undo shows an earlier photo on a new row, with its tiles.
        return shown
            .Select(p => stored.Where(z => ContentHash.Same(z.PhotoSha256, p.PhotoSha256))
                .OrderByDescending(z => z.CreatedAt).ThenBy(z => ScanViewLiveMesh.IdOrder(z.Id), StringComparer.Ordinal).FirstOrDefault())
            .OfType<WallScanZoom>()
            .DistinctBy(z => z.Id)
            .OrderBy(z => z.Id)
            .ToList();
    }

    /// <summary>Copies a file into the zip, hashing it on the way (the row's own hash may be unset).</summary>
    private static async Task<(string Sha, long Size)> CopyAsync(ZipArchive zip, ICaptureFileStore files, WallScanFile row, CancellationToken ct)
    {
        var path = files.ResolvePhysicalPath(row.StoredPath);
        if (path is null || !System.IO.File.Exists(path))
        {
            throw new InvalidOperationException($"The scan file {row.Id} ({row.StoredPath}) is missing from the store; the package would be incomplete.");
        }

        // Tiles and mesh pieces are compressed already.
        await using var source = System.IO.File.OpenRead(path);
        await using var entry = zip.CreateEntry(EntryOf(row), CompressionLevel.NoCompression).Open();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long size = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            await entry.WriteAsync(buffer.AsMemory(0, read), ct);
            size += read;
        }

        return (Convert.ToHexStringLower(hash.GetHashAndReset()), size);
    }

    private static ScanViewPackageZoom Zoom(WallScanZoom z, IReadOnlyList<ScanViewPackageFile> files) => new(
        z.Id, z.PanelId, ContentHash.ToHex(z.PhotoSha256)!, z.GeometryModelId, z.Width, z.Height, z.TileSize, z.FadeFrom, z.FadeTo,
        z.CameraJson, z.CreatedAt, files);
}
