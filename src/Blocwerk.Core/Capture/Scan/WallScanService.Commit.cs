// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>Commit: once every file is in place and verified, the scan is marked received.</summary>
public sealed partial class WallScanService
{
    public async Task<ScanUploadState> CommitAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        var db = await OpenForUploaderAsync(wallId, ct);
        await using (db)
        {
            return await CaptureImportLocks.RunAsync(
                scanId,
                async () =>
                {
                    var (capture, scan, manifest) = await LoadAsync(db, wallId, scanId, ct);
                    await EnsureCreatorAsync(db, capture, ct);
                    var state = State(capture, manifest);
                    if (ScanStates.IsReceived(capture.Status))
                    {
                        return state;
                    }

                    await EnsureWallAsync(db, wallId, ct);
                    if (state.Missing.Count > 0)
                    {
                        throw new ScanUploadException(
                            ScanUploadException.Conflict, $"{state.Missing.Count} file(s) of this scan are still missing.", state.Missing);
                    }

                    EnsureOpen(capture);
                    await ScanPhotoPlaces.EraseAsync(storage, scanId, manifest.AllFiles(), ct);
                    await ReceiveUnderQuotaAsync(db, capture, scan, ct);
                    ScanFileTables.Forget(scanId);
                    logger.LogInformation("Scan {ScanId} on wall {WallId}: received ({Bytes} bytes)", scanId, wallId, state.TotalBytes);
                    return State(capture, manifest);
                },
                ct);
        }
    }

    /// <summary>
    /// Marks the scan received, unless the wall or its uploader reached a limit meanwhile (another scan was committed since
    /// this one began): then it stays open, to be committed once a site admin removed a waiting scan. Under the gate the
    /// begins count under, so two commits cannot both slip under a limit.
    /// </summary>
    private async Task ReceiveUnderQuotaAsync(BlocwerkDbContext db, WallCapture capture, WallScan scan, CancellationToken ct)
    {
        await OpenGate.WaitAsync(ct);
        try
        {
            await EnsureUnderQuotaAsync(db, capture.WallId, capture.CreatedByUserId, scan.TotalBytes, ct);
            capture.Status = WallCaptureStatus.Received;
            capture.Stage = ReceivedStage;
            scan.ReceivedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            OpenGate.Release();
        }
    }
}
