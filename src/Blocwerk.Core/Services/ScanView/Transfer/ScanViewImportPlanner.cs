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
    /// <summary>The largest file taken from a package (scan 3 of The Attic: 1.5 MB, the mesh texture).</summary>
    public const long MaxFileBytes = 64L * 1024 * 1024;

    /// <summary>The most files a package may carry (scan 3 of The Attic, two panels: 401).</summary>
    public const int MaxFiles = 20_000;

    /// <summary>The most bytes a package may unpack to (scan 3 of The Attic: 38 MB).</summary>
    public const long MaxTotalBytes = 1024L * 1024 * 1024;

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

    /// <summary>The ids of the wall's zooms the package's zooms replace: another id, made for a photo the package brings tiles for.</summary>
    /// <param name="db">A context on the target.</param>
    /// <param name="package">The manifest.</param>
    /// <param name="adds">The zooms the import adds.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The replaced zooms' ids.</returns>
    public static async Task<List<Guid>> ReplacedZoomsAsync(BlocwerkDbContext db, ScanViewPackage package, IReadOnlySet<Guid> adds, CancellationToken ct)
    {
        var photos = package.Zooms.Where(z => adds.Contains(z.Id)).Select(z => ContentHash.FromHex(z.PhotoSha256)!).ToList();
        var zooms = await db.WallScanZooms.AsNoTracking().Where(z => z.Panel.WallId == package.WallId).Select(z => new { z.Id, z.PhotoSha256 }).ToListAsync(ct);
        return zooms.Where(z => !adds.Contains(z.Id) && photos.Any(p => ContentHash.Same(p, z.PhotoSha256))).Select(z => z.Id).ToList();
    }

    /// <summary>Why the manifest cannot be imported at all (a name used twice, or past the limits), or null.</summary>
    private static string? Duplicates(ScanViewPackage package)
    {
        var ids = package.Zooms.Select(z => z.Id).Concat(package.Mesh is null ? [] : [package.Mesh.Id])
            .Concat(package.Zooms.SelectMany(z => z.Files).Concat(package.Mesh?.Files ?? []).Select(f => f.Id))
            .ToList();
        var photos = package.Zooms.Select(z => z.PhotoSha256.ToLowerInvariant()).ToList();
        var files = package.Zooms.SelectMany(z => z.Files).Concat(package.Mesh?.Files ?? []).ToList();
        if (ids.Count != ids.Distinct().Count() || photos.Count != photos.Distinct().Count() || files.Count != files.Select(f => f.Entry).Distinct().Count())
        {
            return "the manifest names an id, a photo or a zip entry more than once";
        }

        if (files.Count > MaxFiles || files.Any(f => f.SizeBytes is < 0 or > MaxFileBytes) || files.Sum(f => f.SizeBytes) > MaxTotalBytes)
        {
            return $"the package is larger than a scan view can be (at most {MaxFiles} files, {MaxFileBytes / (1024 * 1024)} MB each, {MaxTotalBytes / (1024 * 1024)} MB in all)";
        }

        return null;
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
        if (await db.WallScanZooms.AsNoTracking().FirstOrDefaultAsync(z => z.Id == zoom.Id, ct) is { } here)
        {
            return here.PanelId == zoom.PanelId && ContentHash.Same(here.PhotoSha256, ContentHash.FromHex(zoom.PhotoSha256))
                && await SameFilesAsync(db, f => f.ZoomId == zoom.Id, zoom.Files, ct)
                ? (true, "this zoom is here already")
                : (false, $"a different zoom with the id {zoom.Id} is here: not overwritten");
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

        // Another zoom for the same photo is replaced by this one (ScanViewImportWriter): the package wins.
        return (false, null);
    }

    private static async Task<bool> SameFilesAsync(
        BlocwerkDbContext db, System.Linq.Expressions.Expression<Func<WallScanFile, bool>> owner, IReadOnlyList<ScanViewPackageFile> files, CancellationToken ct)
    {
        var here = await db.WallScanFiles.AsNoTracking().Where(owner).Select(f => new { f.Id, f.Sha256 }).ToListAsync(ct);
        return here.Count == files.Count
            && files.All(f => here.Any(h => h.Id == f.Id && string.Equals(ContentHash.ToHex(h.Sha256), f.Sha256, StringComparison.OrdinalIgnoreCase)));
    }

    private static async Task<(bool Skip, string? Why)> MeshRefusalAsync(BlocwerkDbContext db, Guid wallId, ScanViewPackageMesh mesh, CancellationToken ct)
    {
        if (await db.WallScanMeshes.AsNoTracking().FirstOrDefaultAsync(m => m.Id == mesh.Id, ct) is { } here)
        {
            return here.GeometryModelId == mesh.GeometryModelId && await SameFilesAsync(db, f => f.MeshId == mesh.Id, mesh.Files, ct)
                ? (true, "this mesh is here already")
                : (false, $"a different mesh with the id {mesh.Id} is here: not overwritten");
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

            if (entry.Length != file.SizeBytes)
            {
                return $"{file.Entry} is not the file the manifest names (size differs)";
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
