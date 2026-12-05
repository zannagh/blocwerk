// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// The scan's cleaned point cloud (<c>cloud/point-cloud.ply</c> of the pipeline's output: cleaned dense cloud, wall
/// model's frame, metres, binary PLY with normals), kept with the scan it was made from (<see cref="ScanStorage.PointCloudFile"/>,
/// <see cref="Entities.WallScan.PointCloudPath"/>) for good: no retention rule removes it; deleting the scan does.
/// </summary>
public sealed class ScanPointCloud(IDbContextFactory<BlocwerkDbContext> dbContextFactory, ICaptureFileStore files)
{
    /// <summary>Where the pipeline writes it, under its output folder.</summary>
    public const string PipelineFile = "cloud/point-cloud.ply";

    /// <summary>The largest cloud kept.</summary>
    public const long MaxBytes = 4L * 1024 * 1024 * 1024;

    /// <summary>
    /// Checks the output's cloud and finds its scan, before anything else of the import is stored; null when the pipeline
    /// wrote no cloud.
    /// </summary>
    /// <param name="root">The pipeline's output folder.</param>
    /// <param name="wallId">The wall being updated or copied.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The scan's id and the cloud's path, or null.</returns>
    /// <exception cref="InvalidOperationException">The cloud is not usable, or not of a received scan of the wall.</exception>
    public async Task<(Guid ScanId, string Path)?> CheckAsync(string root, Guid wallId, CancellationToken ct)
    {
        var path = System.IO.Path.Combine(root, PipelineFile);
        if (!File.Exists(path))
        {
            return null;
        }

        Require(new FileInfo(path).LinkTarget is null && new FileInfo(path).Length <= MaxBytes, "it is a link or too large");
        ScanPlyHeader.Check(path);
        var scanId = ScanIdOf(root);
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var received = await db.WallScans.IgnoreQueryFilters()
            .AnyAsync(s => s.CaptureId == scanId && s.Capture.WallId == wallId && s.ReceivedAt != null, ct);
        Require(received, "the scan it was made from is not a received scan of this wall");
        return (scanId, path);
    }

    /// <summary>Stores a checked cloud in its scan's folder, in place of an earlier one, and records it on the scan.</summary>
    /// <param name="cloud">From <see cref="CheckAsync"/>.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The bytes stored.</returns>
    public Task<long> StoreAsync((Guid ScanId, string Path) cloud, CancellationToken ct) =>
        CaptureImportLocks.RunAsync(cloud.ScanId, () => StoreLockedAsync(cloud.ScanId, cloud.Path, ct), ct);

    private async Task<long> StoreLockedAsync(Guid scanId, string source, CancellationToken ct)
    {
        var storage = new ScanStorage(files);
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var scan = await db.WallScans.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.CaptureId == scanId && s.ReceivedAt != null, ct);
        Require(scan is not null && storage.HasFolder, "its scan is gone");
        var target = storage.FilePath(scanId, ScanStorage.PointCloudFile);
        var part = storage.PartPath(scanId, ScanStorage.PointCloudFile);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
        try
        {
            await using (var from = File.OpenRead(source))
            await using (var to = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
            {
                await from.CopyToAsync(to, ct);
            }

            ScanPlyHeader.Check(part);
            File.Move(part, target, overwrite: true);
        }
        finally
        {
            File.Delete(part);
        }

        (scan!.PointCloudPath, scan.PointCloudBytes) = (ScanStorage.PointCloudFile, new FileInfo(target).Length);
        await db.SaveChangesAsync(ct);
        return scan.PointCloudBytes.Value;
    }

    /// <summary>The scan the output was made from (<c>poses.json</c>'s <c>scanId</c>).</summary>
    private static Guid ScanIdOf(string root)
    {
        var poses = System.IO.Path.Combine(root, "poses.json");
        Require(File.Exists(poses), "the output has no poses.json to say which scan it is");
        using var doc = JsonDocument.Parse(File.ReadAllText(poses));
        Require(
            doc.RootElement.TryGetProperty("scanId", out var id) && id.ValueKind == JsonValueKind.String && Guid.TryParse(id.GetString(), out _),
            "poses.json names no scan");
        return Guid.Parse(id.GetString()!);
    }

    private static void Require(bool ok, string problem)
    {
        if (!ok)
        {
            throw new InvalidOperationException($"The scan's point cloud cannot be used: {problem}.");
        }
    }
}
