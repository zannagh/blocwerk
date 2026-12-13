// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>
/// Writes the zooms and mesh an import adds: every file into the capture store first, then all rows in one transaction,
/// with the package's ids. When anything fails, the files it stored are deleted again, so a failed import leaves neither
/// a row nor a file and can simply be sent again. An added mesh is the wall's live mesh at once, so the import writes
/// <c>wall.manifest</c> with its rows: a cached manifest listing the previous mesh (no longer served) is rebuilt.
/// </summary>
internal sealed class ScanViewImportWriter(ICaptureFileStore files, ILogger logger)
{
    private readonly List<string> written = [];

    /// <summary>Gets a value indicating whether the commit was attempted: after that, a failure no longer deletes the files.</summary>
    public bool CommitAttempted { get; private set; }

    /// <summary>
    /// Gets the stored names of the replaced zooms' files that no other row (a demo copy's) still names, deleted once the
    /// import committed.
    /// </summary>
    public List<string> ReplacedFiles { get; } = [];

    /// <summary>Gets the replaced files that could not be deleted after the commit (left to the orphan sweep).</summary>
    public List<string> KeptReplacedFiles { get; } = [];

    /// <summary>Gets or sets a step run just before the rows commit (tests make it fail).</summary>
    internal Func<Task>? BeforeCommit { get; set; }

    /// <summary>Gets or sets a step run once the commit is attempted (tests make the commit fail).</summary>
    internal Func<Task>? DuringCommit { get; set; }

    /// <summary>Writes the added items; returns how many files were stored.</summary>
    /// <param name="db">A context on the target.</param>
    /// <param name="package">The manifest.</param>
    /// <param name="zip">The package.</param>
    /// <param name="adds">The ids of the zooms and the mesh to add.</param>
    /// <param name="replacedZooms">The target's zooms the added ones replace (same photo, another id).</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The number of files stored.</returns>
    public async Task<int> WriteAsync(
        BlocwerkDbContext db, ScanViewPackage package, ZipArchive zip, IReadOnlySet<Guid> adds, IReadOnlyCollection<Guid> replacedZooms, CancellationToken ct)
    {
        try
        {
            var rows = await RowsAsync(db, package, zip, adds, ct);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            // First the wall row, as a demo copy of this wall takes it: a copy that has read this wall's file rows commits
            // its own, which name the same files, before the check below decides a file is no longer named.
            await WallVersionLock.TakeAsync(db, package.WallId, ct);

            // The package wins over another zoom for the same photo: removed first (its file rows cascade), in this transaction.
            var replaced = await db.WallScanFiles.Where(f => f.ZoomId != null && replacedZooms.Contains(f.ZoomId.Value)).Select(f => f.StoredPath).ToListAsync(ct);
            db.WallScanZooms.RemoveRange(await db.WallScanZooms.Where(z => replacedZooms.Contains(z.Id)).ToListAsync(ct));
            await db.SaveChangesAsync(ct);
            db.AddRange(rows);
            await db.SaveChangesAsync(ct);
            ReplacedFiles.AddRange(await SharedCaptureFiles.UnreferencedScanFilesAsync(db, replaced, ct));
            if (package.Mesh is { } mesh && adds.Contains(mesh.Id))
            {
                await FeedBulkWrite.AppendAsync(
                    db, "scan-view-import", [FeedBulkRows.Manifest(package.WallId, FeedAudience.Wall, FeedBulkWrite.Actor(db))], logger);
            }

            if (BeforeCommit is { } hook)
            {
                await hook();
            }

            // Past this point the rows may be committed: a client that goes away must not take the files with it.
            CommitAttempted = true;
            if (DuringCommit is { } failing)
            {
                await failing();
            }

            await transaction.CommitAsync(CancellationToken.None);
            DeleteReplaced();

            return written.Count;
        }
        catch when (!CommitAttempted)
        {
            ReplacedFiles.Clear();
            DeleteWritten();
            throw;
        }
    }

    /// <summary>Stores the added items' files and builds their rows (not yet added to the context).</summary>
    private async Task<List<object>> RowsAsync(BlocwerkDbContext db, ScanViewPackage package, ZipArchive zip, IReadOnlySet<Guid> adds, CancellationToken ct)
    {
        var models = await db.WallGeometryModels.AsNoTracking().Where(m => m.WallId == package.WallId).Select(m => m.Id).ToListAsync(ct);
        var rows = new List<object>();
        foreach (var zoom in package.Zooms.Where(z => adds.Contains(z.Id)))
        {
            rows.Add(Zoom(zoom, models));
            rows.AddRange(await FilesAsync(zip, zoom.Files, f => f.ZoomId = zoom.Id, ct));
        }

        if (package.Mesh is { } mesh && adds.Contains(mesh.Id))
        {
            // No update session: sessions are not carried, and a mesh without one shows as it is. It counts from the
            // import (ScanViewLiveMesh orders by that time), so it is the wall's live mesh; earlier ones stay as versions.
            rows.Add(new WallScanMesh
            {
                Id = mesh.Id, GeometryModelId = mesh.GeometryModelId, TextureWidth = mesh.TextureWidth, TextureHeight = mesh.TextureHeight,
                CreatedAt = DateTimeOffset.UtcNow,
            });
            rows.AddRange(await FilesAsync(zip, mesh.Files, f => f.MeshId = mesh.Id, ct));
        }

        return rows;
    }

    private static WallScanZoom Zoom(ScanViewPackageZoom z, List<Guid> models) => new()
    {
        Id = z.Id, PanelId = z.PanelId, PhotoSha256 = ContentHash.FromHex(z.PhotoSha256)!,
        GeometryModelId = z.GeometryModelId is { } m && models.Contains(m) ? m : null,
        Width = z.Width, Height = z.Height, TileSize = z.TileSize, FadeFrom = z.FadeFrom, FadeTo = z.FadeTo, CameraJson = z.CameraJson, CreatedAt = z.CreatedAt,
    };

    private async Task<List<WallScanFile>> FilesAsync(ZipArchive zip, IReadOnlyList<ScanViewPackageFile> list, Action<WallScanFile> owner, CancellationToken ct)
    {
        var rows = new List<WallScanFile>();
        foreach (var file in list)
        {
            var entry = zip.GetEntry(file.Entry) ?? throw new InvalidDataException($"{file.Entry} is missing from the package.");
            await using var source = entry.Open();
            var stored = await files.SaveStreamAsync(source, Path.GetExtension(file.Entry), ScanViewImportPlanner.MaxFileBytes, ct);
            written.Add(stored);
            var row = new WallScanFile
            {
                Id = file.Id, Kind = file.Kind, Level = file.Level, Col = file.Col, Row = file.Row, BoxJson = file.BoxJson, StoredPath = stored,
                ContentType = file.ContentType, SizeBytes = file.SizeBytes, Sha256 = ContentHash.FromHex(file.Sha256),
            };
            owner(row);
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>
    /// Deletes the replaced zooms' files once the import committed. A file that cannot be deleted is kept for the orphan
    /// sweep (no row points at it any more): the import itself is done.
    /// </summary>
    private void DeleteReplaced()
    {
        foreach (var name in ReplacedFiles)
        {
            try
            {
                files.Delete(name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                KeptReplacedFiles.Add(name);
            }
        }
    }

    private void DeleteWritten()
    {
        foreach (var name in written)
        {
            files.Delete(name);
        }

        written.Clear();
    }
}
