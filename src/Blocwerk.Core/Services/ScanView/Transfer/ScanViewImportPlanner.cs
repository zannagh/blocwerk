// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Security.Cryptography;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>
/// Checks a <see cref="ScanViewPackage"/> against the target without writing: each zoom needs its panel on the wall
/// showing exactly the photo it was made for, the mesh needs the wall's active model, and every file must be in the zip
/// with its size and hash. Rows the target has already are skipped, so an import can be sent again.
/// </summary>
internal static class ScanViewImportPlanner
{
    /// <summary>The largest file taken from a package.</summary>
    public const long MaxFileBytes = 256L * 1024 * 1024;

    /// <summary>Each zoom and mesh with what an import does with it.</summary>
    /// <param name="db">A context on the target.</param>
    /// <param name="package">The manifest.</param>
    /// <param name="zip">The package.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The items, zooms first.</returns>
    public static async Task<List<ScanViewImportItem>> PlanAsync(BlocwerkDbContext db, ScanViewPackage package, ZipArchive zip, CancellationToken ct)
    {
        if (Duplicates(package) is { } duplicate)
        {
            return [new ScanViewImportItem("package", Guid.Empty, ScanViewImportOutcome.Refused, duplicate)];
        }

        var items = new List<ScanViewImportItem>();
        foreach (var zoom in package.Zooms)
        {
            var why = await ZoomRefusalAsync(db, package.WallId, zoom, ct);
            items.Add(await ItemAsync(db, zip, "zoom", zoom.Id, zoom.Files, why, ct));
        }

        if (package.Mesh is { } mesh)
        {
            var why = await MeshRefusalAsync(db, package.WallId, mesh, ct);
            items.Add(await ItemAsync(db, zip, "mesh", mesh.Id, mesh.Files, why, ct));
        }

        return items;
    }

    /// <summary>The SHA-256 (hex) and size of a zip entry's bytes.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The hash and the size.</returns>
    public static async Task<(string Sha, long Size)> HashAsync(ZipArchiveEntry entry, CancellationToken ct)
    {
        await using var source = entry.Open();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long size = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0 && size <= MaxFileBytes)
        {
            hash.AppendData(buffer, 0, read);
            size += read;
        }

        return (Convert.ToHexStringLower(hash.GetHashAndReset()), size);
    }

    /// <summary>Why the manifest cannot be imported as one transaction (an id or a panel's photo named twice), or null.</summary>
    private static string? Duplicates(ScanViewPackage package)
    {
        var ids = package.Zooms.Select(z => z.Id).Concat(package.Mesh is null ? [] : [package.Mesh.Id])
            .Concat(package.Zooms.SelectMany(z => z.Files).Concat(package.Mesh?.Files ?? []).Select(f => f.Id))
            .ToList();
        var photos = package.Zooms.Select(z => (z.PanelId, Photo: z.PhotoSha256.ToLowerInvariant())).ToList();
        return ids.Count != ids.Distinct().Count() || photos.Count != photos.Distinct().Count()
            ? "the manifest names an id, or a panel's photo, more than once"
            : null;
    }

    private static async Task<ScanViewImportItem> ItemAsync(
        BlocwerkDbContext db, ZipArchive zip, string kind, Guid id, IReadOnlyList<ScanViewPackageFile> files, (bool Skip, string? Why) verdict, CancellationToken ct)
    {
        if (verdict.Skip)
        {
            return new ScanViewImportItem(kind, id, ScanViewImportOutcome.AlreadyThere, verdict.Why);
        }

        var why = verdict.Why ?? await FileRefusalAsync(db, zip, files, ct);
        return why is null
            ? new ScanViewImportItem(kind, id, ScanViewImportOutcome.Add, null)
            : new ScanViewImportItem(kind, id, ScanViewImportOutcome.Refused, why);
    }

    private static async Task<(bool Skip, string? Why)> ZoomRefusalAsync(BlocwerkDbContext db, Guid wallId, ScanViewPackageZoom zoom, CancellationToken ct)
    {
        if (await db.WallScanZooms.AnyAsync(z => z.Id == zoom.Id, ct))
        {
            return (true, "this zoom is here already");
        }

        var panel = await db.WallPanels.AsNoTracking().Where(p => p.Id == zoom.PanelId).Select(p => new { p.WallId, p.PhotoSha256 }).FirstOrDefaultAsync(ct);
        var sha = ContentHash.FromHex(zoom.PhotoSha256);
        if (panel is null || panel.WallId != wallId)
        {
            return (false, $"panel {zoom.PanelId} is not on this wall here: replay the journal package first");
        }

        if (!ContentHash.Same(panel.PhotoSha256, sha))
        {
            return (false, $"panel {zoom.PanelId} shows another photo here than the tiles were made for");
        }

        var samePhoto = (await db.WallScanZooms.AsNoTracking().Where(z => z.PanelId == zoom.PanelId).Select(z => z.PhotoSha256).ToListAsync(ct))
            .Any(s => ContentHash.Same(s, sha));
        return samePhoto ? (true, "this panel's photo has a zoom here already") : (false, null);
    }

    private static async Task<(bool Skip, string? Why)> MeshRefusalAsync(BlocwerkDbContext db, Guid wallId, ScanViewPackageMesh mesh, CancellationToken ct)
    {
        if (await db.WallScanMeshes.AnyAsync(m => m.Id == mesh.Id, ct))
        {
            return (true, "this mesh is here already");
        }

        var model = await db.WallGeometryModels.AsNoTracking().Where(m => m.Id == mesh.GeometryModelId).Select(m => new { m.WallId, m.IsActive }).FirstOrDefaultAsync(ct);
        return model is null || model.WallId != wallId
            ? (false, $"the mesh's model {mesh.GeometryModelId} is not this wall's here")
            : model.IsActive ? (false, null) : (false, $"the mesh's model {mesh.GeometryModelId} is not the wall's active model here, so it would never show");
    }

    private static async Task<string?> FileRefusalAsync(BlocwerkDbContext db, ZipArchive zip, IReadOnlyList<ScanViewPackageFile> files, CancellationToken ct)
    {
        var ids = files.Select(f => f.Id).ToList();
        if (await db.WallScanFiles.AnyAsync(f => ids.Contains(f.Id), ct))
        {
            return "a file of it is here already under another zoom or mesh";
        }

        foreach (var file in files)
        {
            if (zip.GetEntry(file.Entry) is not { } entry)
            {
                return $"{file.Entry} is missing from the package";
            }

            var (sha, size) = await HashAsync(entry, ct);
            if (size != file.SizeBytes || size > MaxFileBytes || !string.Equals(sha, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                return $"{file.Entry} is not the file the manifest names (size or hash differ)";
            }
        }

        return null;
    }
}
