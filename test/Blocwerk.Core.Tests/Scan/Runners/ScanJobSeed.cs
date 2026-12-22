// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>A received scan with two files in the runner fixture's store, and its queued scan job.</summary>
internal static class ScanJobSeed
{
    public const string Video = "video/seg0-000.mov";

    public const string Depth = "depth/d000001.png";

    public static readonly Dictionary<string, byte[]> Files = new()
    {
        [Video] = Enumerable.Range(0, 5000).Select(i => (byte)(i % 251)).ToArray(),
        [Depth] = [137, 80, 78, 71, 1, 2, 3],
    };

    /// <summary>Seeds the scan and queues its job on <paramref name="wallId"/> (with <paramref name="create"/>, a create job: no model), with <paramref name="photo"/> as one more file.</summary>
    public static async Task<GpuJob> AddAsync(RunnerFixture f, Guid wallId, bool create = false, (string Name, byte[] Bytes)? photo = null)
    {
        var all = photo is { } extra ? Files.Append(new(extra.Name, extra.Bytes)).ToList() : Files.ToList();
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        var scanId = Guid.NewGuid();
        var storage = new ScanStorage(f.Files);
        foreach (var (name, bytes) in all)
        {
            var path = storage.FilePath(scanId, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, bytes);
        }

        var manifest = new JsonObject
        {
            ["schemaVersion"] = "blocwerk-scan/1",
            ["scanId"] = scanId.ToString().ToUpperInvariant(),
            ["files"] = new JsonArray(all.Select(p => (JsonNode)new JsonObject
            {
                ["name"] = p.Key, ["bytes"] = p.Value.Length, ["sha256"] = Sha(p.Value),
            }).ToArray()),
        }.ToJsonString();
        await using (var db = f.Harness.CreateContext())
        {
            db.WallCaptures.Add(new WallCapture
            {
                Id = scanId, WallId = wallId, CreatedByUserId = f.Harness.Owner.Id, Status = WallCaptureStatus.ProcessingQueued,
                GeometryMode = WallCaptureGeometryMode.Device,
            });
            db.WallScans.Add(new WallScan { CaptureId = scanId, SchemaVersion = "blocwerk-scan/1", ManifestJson = manifest, ReceivedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        var bundle = await f.Files.SaveAsync([1, 2, 3], ".zip", CancellationToken.None);
        return await f.Queue.EnqueueAsync(
            new GpuJob
            {
                WallId = wallId, CaptureId = scanId, GeometryModelId = create ? Guid.Empty : Guid.NewGuid(), Kind = GpuJobKind.ProcessScan, Quality = SplatQuality.Draft,
                BundlePath = bundle, BundleBytes = 3, BundleSha256 = Sha([1, 2, 3]), PreparedPath = bundle,
            },
            CancellationToken.None);
    }

    /// <summary>Lets the runner process scans (as its hello would).</summary>
    public static async Task CanProcessScansAsync(WallTestHarness h, GpuRunner runner, string capabilities = "splat,process-scan")
    {
        await using var db = h.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Capabilities, capabilities));
        runner.Capabilities = capabilities;
    }

    public static async Task<WallCaptureStatus> ScanStatusAsync(WallTestHarness h, Guid scanId)
    {
        await using var db = h.CreateContext();
        return await db.WallCaptures.IgnoreQueryFilters().Where(c => c.Id == scanId).Select(c => c.Status).FirstAsync();
    }

    public static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
