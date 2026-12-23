// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Two 3D runners of somebody who serves no wall with them: a revoked one with a failed training of <c>wall</c> and a live one
/// (runner-remove.spec).
/// </summary>
internal static class SeedRunners
{
    public static void Add(BlocwerkDbContext db, Wall wall, Guid ownerId)
    {
        var failedAt = DateTimeOffset.UtcNow.AddDays(-2);
        var old = Runner("Old GPU", ownerId, "dummy-hash-old-gpu");
        old.RevokedAt = DateTimeOffset.UtcNow.AddDays(-1);
        var scan = new WallCapture
        {
            WallId = wall.Id, CreatedByUserId = ownerId, GeometryMode = WallCaptureGeometryMode.Device, Status = WallCaptureStatus.Imported,
        };
        var job = new GpuJob
        {
            WallId = wall.Id, CaptureId = scan.Id, Status = GpuJobStatus.Failed, CompletedAt = failedAt,
            BundlePath = "splat.zip", PreparedPath = "splat.zip", BundleSha256 = new string('0', 64),
        };
        db.AddRange(
            old, Runner("Garage PC", ownerId, "dummy-hash-garage-pc"), scan, job,
            new GpuRunnerFailure { RunnerId = old.Id, JobId = job.Id, WallId = wall.Id, At = failedAt, Reason = "out of memory" });
    }

    private static GpuRunner Runner(string name, Guid ownerId, string keyHash) => new()
    {
        Name = name, OwnerUserId = ownerId, Scope = RunnerScope.Owned, KeyHash = keyHash, KeyPrefix = "bwr_dummy",
    };
}
