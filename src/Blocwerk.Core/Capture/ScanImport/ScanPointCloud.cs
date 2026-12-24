// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// The scan's cleaned point cloud (<c>cloud/point-cloud.ply</c> of the pipeline's output: cleaned dense cloud, wall
/// model's frame, metres, binary PLY with normals), kept with the scan it was made from (<see cref="ScanStorage.PointCloudFile"/>,
/// <see cref="Entities.WallScan.PointCloudPath"/>) for good: no retention rule removes it, and a later cloud keeps the
/// earlier one beside it (<see cref="ScanPointCloudFiles.Archived"/>). Deleting the scan removes them all.
/// </summary>
public sealed class ScanPointCloud(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory, ICaptureFileStore files, ILogger<ScanPointCloud>? logger = null)
{
    /// <summary>Where the pipeline writes it, under its output folder.</summary>
    public const string PipelineFile = "cloud/point-cloud.ply";

    /// <summary>The largest cloud kept.</summary>
    public const long MaxBytes = 4L * 1024 * 1024 * 1024;

    private readonly ILogger log = logger ?? NullLogger<ScanPointCloud>.Instance;

    /// <summary>
    /// Checks the output's cloud and finds its scan, before anything else of the import is stored; null (and a warning)
    /// when the pipeline wrote no cloud.
    /// </summary>
    /// <param name="root">The pipeline's output folder.</param>
    /// <param name="wallId">The wall the scan belongs to.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The scan's id and the cloud's path, or null.</returns>
    /// <exception cref="UserFacingException">The cloud is not usable, or not of a received scan of the wall.</exception>
    public async Task<(Guid ScanId, string Path)?> CheckAsync(string root, Guid wallId, CancellationToken ct)
    {
        var path = Path.GetFullPath(Path.Combine(root, PipelineFile));
        if (!File.Exists(path))
        {
            log.LogWarning("The scan output {Root} for wall {WallId} has no cleaned point cloud ({File}); the scan keeps none", root, wallId, PipelineFile);
            return null;
        }

        ScanPointCloudFiles.Require(!ScanPointCloudFiles.IsLinked(path, Path.GetFullPath(root)), "it, or a folder it is in, is a link");
        ScanPointCloudFiles.Require(new FileInfo(path).Length <= MaxBytes, "it is larger than 4 GB");
        ScanPlyHeader.Check(path);
        var scanId = ScanIdOf(root);
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var received = await db.WallScans.IgnoreQueryFilters()
            .AnyAsync(s => s.CaptureId == scanId && s.Capture.WallId == wallId && s.ReceivedAt != null, ct);
        ScanPointCloudFiles.Require(received, "the scan it was made from is not a received scan of this wall");
        return (scanId, path);
    }

    /// <summary>
    /// Stores a checked cloud in its scan's folder and records it on the scan. An earlier cloud is kept under a dated name;
    /// the new one takes its place only after the database has it.
    /// </summary>
    /// <param name="cloud">From <see cref="CheckAsync"/>.</param>
    /// <param name="ct">Cancellation.</param>
    /// <param name="heldScanLock">
    /// The scan whose lock the caller already holds (a scan job's import). When it is the cloud's scan, the store runs
    /// without taking the lock again: the lock is a semaphore per id, not re-entrant, so taking it twice waits forever.
    /// </param>
    /// <returns>The bytes stored.</returns>
    public Task<long> StoreAsync((Guid ScanId, string Path) cloud, CancellationToken ct, Guid? heldScanLock = null) =>
        heldScanLock == cloud.ScanId
            ? StoreLockedAsync(cloud.ScanId, cloud.Path, ct)
            : CaptureImportLocks.RunAsync(cloud.ScanId, () => StoreLockedAsync(cloud.ScanId, cloud.Path, ct), ct);

    private async Task<long> StoreLockedAsync(Guid scanId, string source, CancellationToken ct)
    {
        var storage = new ScanStorage(files);
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var scan = await db.WallScans.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.CaptureId == scanId && s.ReceivedAt != null, ct);
        ScanPointCloudFiles.Require(scan is not null && storage.HasFolder, "its scan is gone");
        var target = storage.FilePath(scanId, ScanStorage.PointCloudFile);
        var part = storage.PartPath(scanId, ScanStorage.PointCloudFile);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        ScanPointCloudFiles.RemoveParts(Path.GetDirectoryName(target)!, DateTimeOffset.MaxValue);
        try
        {
            var bytes = await ScanPointCloudFiles.CopyAsync(source, part, MaxBytes, ct);
            (scan!.PointCloudPath, scan.PointCloudBytes) = (ScanStorage.PointCloudFile, bytes);
            await db.SaveChangesAsync(ct);
            ScanPointCloudFiles.Replace(part, target);
            return bytes;
        }
        finally
        {
            File.Delete(part);
        }
    }

    /// <summary>The scan the output was made from (<c>poses.json</c>'s <c>scanId</c>).</summary>
    private static Guid ScanIdOf(string root)
    {
        var poses = Path.Combine(root, "poses.json");
        ScanPointCloudFiles.Require(File.Exists(poses), "the output has no poses.json to say which scan it is");
        using var doc = JsonDocument.Parse(File.ReadAllText(poses));
        ScanPointCloudFiles.Require(
            doc.RootElement.TryGetProperty("scanId", out var id) && id.ValueKind == JsonValueKind.String && Guid.TryParse(id.GetString(), out _),
            "poses.json names no scan");
        return Guid.Parse(id.GetString()!);
    }
}
