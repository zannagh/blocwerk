// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>
/// Stores a scan's zoom tiles, cameras and mesh pieces (<see cref="ScanViewerFolder"/>) with the update the scan was just
/// staged as. Each photo's tiles go to the staged panel at its place, which must hold exactly that photo; they show once
/// the update is applied, and go with it when it is discarded. The mesh waits for the update in the same way
/// (<see cref="WallScanMesh.UpdateSessionId"/>). All or nothing: on any failure no row and no file is left, and the staged
/// update is discarded.
/// </summary>
public sealed class ScanViewerImporter(IDbContextFactory<BlocwerkDbContext> dbContextFactory, ICaptureFileStore files)
{
    /// <summary>The refusal when a photo's tiles were made for other bytes than the panel holds.</summary>
    public const string OtherPhoto = "The scan's zoom tiles were made for another photo than the one staged on the panel.";

    /// <summary>Stores <paramref name="folder"/> with the wall's open scan update.</summary>
    /// <param name="folder">The checked viewer folder.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="bigUpdate">The update service the scan was staged with; discards the update when storing fails.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What was stored.</returns>
    public async Task<ScanViewerImportResult> StageAsync(
        ScanViewerFolder folder, Guid wallId, IWallBigUpdateService bigUpdate, CancellationToken ct)
    {
        Guid? sessionId = null;
        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync(ct);
            var session = await WallUpdateSessions.FindOpenAsync(db, wallId, ct);
            if (session is not { ScanModelId: { } modelId })
            {
                // Not a scan update (or none): leave whatever is open alone.
                throw new InvalidOperationException("The wall has no open scan update to store the zoom data with.");
            }

            sessionId = session.Id;
            return await StoreAsync(db, folder, session, modelId, ct);
        }
        catch (Exception failure) when (sessionId is not null)
        {
            try
            {
                await bigUpdate.DiscardAsync(wallId, sessionId);
            }
            catch (Exception discard)
            {
                throw new AggregateException("Storing the scan's zoom data failed, and so did discarding its update.", failure, discard);
            }

            throw;
        }
    }

    private async Task<ScanViewerImportResult> StoreAsync(
        BlocwerkDbContext db, ScanViewerFolder folder, WallUpdateSession session, Guid modelId, CancellationToken ct)
    {
        var panels = await StagedPanelsAsync(db, session, ct);
        var writer = new ScanViewerFileWriter(folder, files);
        var rows = new List<object>();
        var (stored, skipped) = (new List<string>(), new List<string>());
        List<string> replaced;
        try
        {
            foreach (var photo in folder.Manifest.Photos)
            {
                if (!panels.TryGetValue((photo.Col!.Value, photo.Row!.Value), out var panel))
                {
                    skipped.Add(photo.Name);
                    continue;
                }

                if (!ContentHash.Same(panel.Sha, ContentHash.FromHex(photo.PhotoSha256)))
                {
                    throw new InvalidOperationException($"{OtherPhoto} ({photo.Name})");
                }

                rows.AddRange(await ScanViewerRows.ZoomAsync(writer, photo, panel.Id, modelId, ct));
                stored.Add(photo.Name);
            }

            if (folder.Manifest.Mesh is { } mesh)
            {
                rows.AddRange(await ScanViewerRows.MeshAsync(writer, mesh, modelId, session.Id, ct));
            }

            replaced = await ReplaceAsync(db, rows, session.Id, ct);
        }
        catch
        {
            writer.DeleteWritten();
            throw;
        }

        DeleteFiles(replaced);
        return new ScanViewerImportResult(stored, skipped, Count(rows, WallScanFileKind.Tile), Count(rows, WallScanFileKind.MeshChunk));
    }

    private static int Count(IEnumerable<object> rows, WallScanFileKind kind) => rows.OfType<WallScanFile>().Count(f => f.Kind == kind);

    /// <summary>The update's staged panels by place, with the hash of the photo each will show.</summary>
    private static async Task<Dictionary<(int Col, int Row), (Guid Id, byte[]? Sha)>> StagedPanelsAsync(
        BlocwerkDbContext db, WallUpdateSession session, CancellationToken ct)
    {
        var panels = await db.WallPanels.AsNoTracking()
            .Where(p => p.WallId == session.WallId && p.Generation == session.StagedGeneration && p.StagedPhoto != null)
            .Select(p => new { p.Id, p.Col, p.Row, p.StagedPhotoSha256 })
            .ToListAsync(ct);
        return panels.ToDictionary(p => (p.Col, p.Row), p => (p.Id, p.StagedPhotoSha256));
    }

    /// <summary>
    /// Adds <paramref name="rows"/> in one transaction, in place of what an earlier run stored for the same panels and
    /// photos and for the same update's mesh. Returns the stored names of the files that lost their rows.
    /// </summary>
    private static async Task<List<string>> ReplaceAsync(BlocwerkDbContext db, List<object> rows, Guid sessionId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var zoomIds = new List<Guid>();
        foreach (var zoom in rows.OfType<WallScanZoom>())
        {
            zoomIds.AddRange(await db.WallScanZooms
                .Where(z => z.PanelId == zoom.PanelId && z.PhotoSha256 == zoom.PhotoSha256).Select(z => z.Id).ToListAsync(ct));
        }

        var meshIds = await db.WallScanMeshes.Where(m => m.UpdateSessionId == sessionId).Select(m => m.Id).ToListAsync(ct);
        var replaced = await db.WallScanFiles
            .Where(f => (f.ZoomId != null && zoomIds.Contains(f.ZoomId.Value)) || (f.MeshId != null && meshIds.Contains(f.MeshId.Value)))
            .Select(f => f.StoredPath)
            .ToListAsync(ct);
        db.RemoveRange(await db.WallScanZooms.Where(z => zoomIds.Contains(z.Id)).ToListAsync(ct));
        db.RemoveRange(await db.WallScanMeshes.Where(m => meshIds.Contains(m.Id)).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
        db.AddRange(rows);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return replaced;
    }

    /// <summary>The files of replaced rows (each stored under a name of its own). One that cannot go now is left to the capture sweep.</summary>
    private void DeleteFiles(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            try
            {
                files.Delete(name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The rows are gone, so the sweep finds the file an orphan and deletes it.
            }
        }
    }
}
