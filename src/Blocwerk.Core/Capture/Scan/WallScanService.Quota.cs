// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// What received scans may keep on disk (<see cref="ScanUploadOptions"/>): a wall holds at most a few that wait, and one
/// user has at most so many bytes of waiting or failed scans from a rolling window. Checked when a new scan begins and
/// again when one commits, so scans begun in parallel cannot all slip under a limit.
/// </summary>
public sealed partial class WallScanService
{
    /// <summary>
    /// A scan that takes room under the limits: received, or queued, processing or importing, or its proposed model waits
    /// (<see cref="ScanStates.IsWaiting"/>).
    /// An imported or failed scan leaves this set, so a wall is not blocked by scans already turned into updates (a failed
    /// one still counts against its uploader's bytes).
    /// </summary>
    internal static readonly Expression<Func<WallCapture, bool>> Waiting =
        c => c.GeometryMode == WallCaptureGeometryMode.Device
             && ((c.Status >= WallCaptureStatus.Received && c.Status <= WallCaptureStatus.Importing) || c.Status == WallCaptureStatus.ModelProposed);

    /// <summary>409 when the wall holds its share of waiting scans, or the user's window would go over with <paramref name="bytes"/>.</summary>
    private async Task EnsureUnderQuotaAsync(BlocwerkDbContext db, Guid wallId, Guid userId, long bytes, CancellationToken ct)
    {
        var onWall = await db.WallCaptures.AsNoTracking().Where(Waiting).CountAsync(c => c.WallId == wallId, ct);
        if (onWall >= scanOptions.MaxWaitingScansPerWall)
        {
            throw new ScanUploadException(
                ScanUploadException.Conflict,
                $"This wall already has {scanOptions.MaxWaitingScansPerWall} scans waiting; a site admin can remove one.");
        }

        var used = await BytesInWindowAsync(db, userId, ct);
        if (used + bytes > scanOptions.MaxBytesPerUser)
        {
            throw new ScanUploadException(
                ScanUploadException.Conflict,
                $"You have uploaded {Gb(used)} of scans in the last {scanOptions.UserWindow.TotalDays:0} days and this one is {Gb(bytes)}; "
                + $"the limit is {Gb(scanOptions.MaxBytesPerUser)}. A site admin can remove one of your waiting or failed scans.");
        }
    }

    /// <summary>
    /// The bytes of the user's waiting and failed scans received inside the window, over all walls. A failed scan keeps its
    /// files, so it counts until a site admin or retention removes it, or retention removes its raw files.
    /// </summary>
    private async Task<long> BytesInWindowAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        var since = DateTimeOffset.UtcNow - scanOptions.UserWindow;
        var mine = db.WallCaptures.Where(c => c.CreatedByUserId == userId && c.GeometryMode == WallCaptureGeometryMode.Device);
        var received = await db.WallScans.AsNoTracking()
            .Join(mine, s => s.CaptureId, c => c.Id, (s, c) => new { s.CaptureId, s.ReceivedAt, s.TotalBytes, c.Status })
            .ToListAsync(ct);

        // Filtered in memory: SQLite (the tests) cannot compare DateTimeOffset, and removed raw files are marked on disk.
        return received
            .Where(s => s.ReceivedAt >= since && HoldsBytes(s.CaptureId, s.Status))
            .Sum(s => s.TotalBytes);
    }

    private bool HoldsBytes(Guid scanId, WallCaptureStatus status) =>
        ScanStates.IsWaiting(status)
        || (status == WallCaptureStatus.ProcessingFailed && !(storage.HasFolder && ScanRawFiles.IsGone(storage, scanId)));

    private static string Gb(long bytes) => $"{bytes / (1024.0 * 1024 * 1024):0.#} GB";
}
