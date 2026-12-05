// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>
/// Writes the zooms and mesh an import adds: every file into the capture store first, then all rows in one transaction,
/// with the package's ids. When anything fails, the files it stored are deleted again, so a failed import leaves neither
/// a row nor a file and can simply be sent again.
/// </summary>
internal sealed class ScanViewImportWriter(ICaptureFileStore files)
{
    private readonly List<string> written = [];

    /// <summary>Gets or sets a step run just before the rows commit (tests make it fail).</summary>
    internal Func<Task>? BeforeCommit { get; set; }

    /// <summary>Writes the added items; returns how many files were stored.</summary>
    /// <param name="db">A context on the target.</param>
    /// <param name="package">The manifest.</param>
    /// <param name="zip">The package.</param>
    /// <param name="adds">The ids of the zooms and the mesh to add.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The number of files stored.</returns>
    public async Task<int> WriteAsync(BlocwerkDbContext db, ScanViewPackage package, ZipArchive zip, IReadOnlySet<Guid> adds, CancellationToken ct)
    {
        var committing = false;
        try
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
                // No update session: sessions are not carried, and a mesh without one shows as it is.
                rows.Add(new WallScanMesh
                {
                    Id = mesh.Id, GeometryModelId = mesh.GeometryModelId, TextureWidth = mesh.TextureWidth, TextureHeight = mesh.TextureHeight,
                    CreatedAt = mesh.CreatedAt,
                });
                rows.AddRange(await FilesAsync(zip, mesh.Files, f => f.MeshId = mesh.Id, ct));
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.AddRange(rows);
            await db.SaveChangesAsync(ct);
            if (BeforeCommit is { } hook)
            {
                await hook();
            }

            // Past this point the rows may be committed: a client that goes away must not take the files with it.
            committing = true;
            await transaction.CommitAsync(CancellationToken.None);
            return written.Count;
        }
        catch when (!committing)
        {
            DeleteWritten();
            throw;
        }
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

    private void DeleteWritten()
    {
        foreach (var name in written)
        {
            files.Delete(name);
        }

        written.Clear();
    }
}
