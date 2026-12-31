// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>Begin: the manifest is validated, the scan opened (or resumed), and the missing files are named.</summary>
public sealed partial class WallScanService
{
    public async Task EnsureMayBeginAsync(Guid wallId, CancellationToken ct)
    {
        var db = await OpenForUploaderAsync(wallId, ct);
        await using (db)
        {
            await EnsureWallAsync(db, wallId, ct);
        }
    }

    public async Task<ScanUploadState> BeginAsync(Guid wallId, string manifestJson, CancellationToken ct)
    {
        var db = await OpenForUploaderAsync(wallId, ct);
        await using (db)
        {
            await EnsureWallAsync(db, wallId, ct);
            var manifest = JsonSerializer.Deserialize<ScanManifest>(manifestJson, CapturePackageFiles.Json)
                           ?? throw new JsonException("The manifest is empty.");
            var problems = ScanManifestValidator.Validate(manifest, wallId, scanOptions.MaxPackageBytes);
            if (problems.Count > 0)
            {
                throw new ScanUploadException(ScanUploadException.BadRequest, "The scan manifest is not valid.", problems);
            }

            // The wall is the URL's (the capture holds it): the manifest is stored as sent, whether or not it names it.
            var scanId = manifest.ScanId!.Value;
            return await CaptureImportLocks.RunAsync(
                scanId, () => BeginLockedAsync(db, wallId, scanId, manifest, manifestJson, ct), ct);
        }
    }

    /// <summary>The wall must exist. Every wall takes scans: there is no setting to switch on first.</summary>
    private static async Task EnsureWallAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        if (!await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == wallId, ct))
        {
            throw new ScanUploadException(ScanUploadException.NotFound, "There is no such wall.");
        }

        // Before a byte is uploaded, so the scan stays on the phone instead of failing on the server.
        if (await OwnRunners.OwnRunnersOnlyWalls.HasHoldsToFindAsync(db, wallId, ct))
        {
            throw new ScanUploadException(ScanUploadException.Conflict, OwnRunners.OwnRunnersOnlyException.NoPhoneScan);
        }
    }

    private async Task<ScanUploadState> BeginLockedAsync(
        BlocwerkDbContext db, Guid wallId, Guid scanId, ScanManifest manifest, string json, CancellationToken ct)
    {
        var capture = await db.WallCaptures.FirstOrDefaultAsync(c => c.Id == scanId, ct);
        if (capture is null)
        {
            return await OpenNewAsync(db, wallId, scanId, manifest, json, ct);
        }

        if (capture.WallId != wallId || capture.GeometryMode != WallCaptureGeometryMode.Device)
        {
            throw new ScanUploadException(ScanUploadException.Conflict, "This scanId is already in use; start the scan again with a new one.");
        }

        await EnsureCreatorAsync(db, capture, ct);
        var scan = await db.WallScans.FirstAsync(s => s.CaptureId == scanId, ct);
        if (capture.Status != WallCaptureStatus.Draft)
        {
            return SameManifest(scan.ManifestJson, json)
                ? State(capture, manifest)
                : throw new ScanUploadException(ScanUploadException.Conflict, "This scan was received already; a changed package needs a new scanId.");
        }

        DropChangedFiles(scanId, JsonSerializer.Deserialize<ScanManifest>(scan.ManifestJson, CapturePackageFiles.Json)!, manifest);
        Describe(scan, manifest, json);

        // A resume is activity: retention counts the upload's idle time from here, not from its last file.
        if (storage.HasFolder)
        {
            storage.Touch(scanId);
        }

        var state = State(capture, manifest);
        EnsureSpace(state.TotalBytes - state.ReceivedBytes - HeldChunkBytes(scanId, manifest));
        await db.SaveChangesAsync(ct);
        ScanFileTables.Changed(scanId);
        return Begun(state);
    }

    /// <summary>A new scan: within the open-scan caps and the free space, its capture, row and folder are made.</summary>
    private async Task<ScanUploadState> OpenNewAsync(BlocwerkDbContext db, Guid wallId, Guid scanId, ScanManifest manifest, string json, CancellationToken ct)
    {
        await OpenGate.WaitAsync(ct);
        try
        {
            await EnsureUnderCapsAsync(db, wallId, ct);
            var bytes = manifest.AllFiles().Sum(f => f.Bytes ?? 0);
            await EnsureUnderQuotaAsync(db, wallId, db.CurrentUserId, bytes, ct);
            EnsureSpace(bytes);
            var capture = Open(db, wallId, scanId, manifest, json);
            await db.SaveChangesAsync(ct);
            ScanFileTables.Changed(scanId);
            return Begun(State(capture, manifest));
        }
        finally
        {
            OpenGate.Release();
        }
    }

    /// <summary>
    /// At most <see cref="MaxOpenScansPerUser"/> open scans per user and <see cref="MaxOpenScansPerWall"/> per wall, so
    /// begun-and-forgotten uploads cannot fill the disk; an abandoned one is removed by retention after a while.
    /// </summary>
    private static async Task EnsureUnderCapsAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var userId = db.CurrentUserId;
        var open = await db.WallCaptures.AsNoTracking()
            .Where(c => c.GeometryMode == WallCaptureGeometryMode.Device && c.Status == WallCaptureStatus.Draft
                        && (c.WallId == wallId || c.CreatedByUserId == userId))
            .Select(c => new { c.WallId, c.CreatedByUserId })
            .ToListAsync(ct);
        if (open.Count(c => c.CreatedByUserId == userId) >= MaxOpenScansPerUser)
        {
            throw new ScanUploadException(
                ScanUploadException.Conflict,
                $"You have {MaxOpenScansPerUser} scan uploads open already. Finish one of them (send it again to resume it) before you begin another.");
        }

        if (open.Count(c => c.WallId == wallId) >= MaxOpenScansPerWall)
        {
            throw new ScanUploadException(
                ScanUploadException.Conflict,
                $"This wall has {MaxOpenScansPerWall} scan uploads open already. Finish one of them before you begin another.");
        }
    }

    private ScanUploadState Begun(ScanUploadState state)
    {
        logger.LogInformation(
            "Scan {ScanId} on wall {WallId}: begun, {Missing} of {Total} file(s) missing", state.ScanId, state.WallId, state.Missing.Count, state.TotalFiles);
        return state;
    }

    private WallCapture Open(BlocwerkDbContext db, Guid wallId, Guid scanId, ScanManifest manifest, string json)
    {
        if (!storage.HasFolder)
        {
            throw new InvalidOperationException("The capture store has no folder for scans.");
        }

        var capture = new WallCapture
        {
            Id = scanId,
            WallId = wallId,
            CreatedByUserId = db.CurrentUserId,
            GeometryMode = WallCaptureGeometryMode.Device,
            Stage = UploadingStage,
            Notes = $"iPhone scan ({manifest.Device?.Model})",
        };
        var scan = new WallScan { CaptureId = scanId, SchemaVersion = ScanPackageLimits.SchemaV1, ManifestJson = json };
        Describe(scan, manifest, json);
        db.WallCaptures.Add(capture);
        db.WallScans.Add(scan);
        Directory.CreateDirectory(storage.Folder(scanId));
        return capture;
    }

    private static void Describe(WallScan scan, ScanManifest manifest, string json)
    {
        scan.ManifestJson = json;
        var files = manifest.AllFiles();
        scan.FileCount = files.Count;
        scan.TotalBytes = files.Sum(f => f.Bytes ?? 0);
        scan.DeviceModel = manifest.Device?.Model;
        scan.AppVersion = manifest.App?.Version;
        scan.Synthetic = manifest.Synthetic ?? false;
    }

    /// <summary>True for the same JSON, however it is spaced or ordered: unknown members count too.</summary>
    private static bool SameManifest(string stored, string sent)
    {
        if (stored == sent)
        {
            return true;
        }

        using var left = JsonDocument.Parse(stored);
        using var right = JsonDocument.Parse(sent);
        return JsonElement.DeepEquals(left.RootElement, right.RootElement);
    }

    /// <summary>
    /// A received file the new manifest no longer lists with the same hash is dropped, so it is sent again, and so are the
    /// chunks of it that arrived (its <c>.part</c> and the hash beside it), so a dropped file leaves nothing on disk. Taken
    /// without the file's lock (a begin holds the scan's; the other order could deadlock): a chunk still writing an
    /// unlinked <c>.part</c> finds it gone or shorter at its next step and is answered 409, and the upload goes on from
    /// the server's count.
    /// </summary>
    private void DropChangedFiles(Guid scanId, ScanManifest previous, ScanManifest now)
    {
        var current = now.AllFiles().ToDictionary(f => f.Name!, f => f.Sha256, StringComparer.Ordinal);
        foreach (var old in previous.AllFiles().Where(f => !current.TryGetValue(f.Name!, out var sha) || sha != f.Sha256))
        {
            // Asked first: Delete throws for a folder that does not exist (nothing of its kind has arrived yet).
            foreach (var path in new[] { storage.FilePath(scanId, old.Name!), storage.PartPath(scanId, old.Name!), storage.PartShaPath(scanId, old.Name!) })
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }

    /// <summary>Refuses when the store's volume would keep less than the margin free after <paramref name="bytes"/> more.</summary>
    private void EnsureSpace(long bytes)
    {
        var needed = bytes + scanOptions.MinFreeDiskBytes;
        var free = FreeSpace();
        if (free < needed)
        {
            logger.LogWarning(
                "Scan upload refused: {Free} MB free, {Needed} MB needed (SCAN__MINFREEDISKGB)", free / (1024 * 1024), needed / (1024 * 1024));
            throw new ScanUploadException(
                ScanUploadException.Conflict,
                "The server does not have enough free space for this scan right now. Try again later, or contact the administrator.");
        }
    }
}
