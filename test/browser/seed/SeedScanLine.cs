// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>Walls without a photo, each with its first 3D scan in another state, and a plain member on all of them.</summary>
internal static class SeedScanLine
{
    public static void Add(BlocwerkDbContext db, Guid ownerId, Guid memberId, Guid runs, Guid model, Guid failed, Guid updateFailed, Guid notChecked)
    {
        AddScan(runs, WallCaptureStatus.Processing);
        AddScan(model, WallCaptureStatus.ModelProposed);
        AddScan(failed, WallCaptureStatus.ProcessingFailed, "A photo could not be placed on the scan");
        AddRun(updateFailed, WallRefreshStatus.Failed, "The holds could not be saved. Please try again.");
        AddRun(notChecked, WallRefreshStatus.Discarded, "Discarded after a day without activity.");

        // As the update worker leaves them: the run ended and its update session is closed.
        void AddRun(Guid wallId, WallRefreshStatus status, string error)
        {
            var scan = AddScan(wallId, WallCaptureStatus.Imported);
            var now = DateTimeOffset.UtcNow;
            var session = new WallUpdateSession
            {
                WallId = wallId, StagedGeneration = 1, CreatedByUserId = ownerId, Status = WallUpdateSessionStatus.Discarded,
            };
            db.AddRange(
                session,
                new GpuJob
                {
                    WallId = wallId, CaptureId = scan.Id, Kind = GpuJobKind.ProcessScan, Status = GpuJobStatus.Succeeded, CompletedAt = now, InstalledAt = now,
                    BundlePath = "scan.zip", PreparedPath = "scan.zip", BundleSha256 = new string('0', 64),
                },
                new WallRefresh
                {
                    WallId = wallId, CreatedByUserId = ownerId, Status = status, Error = error, UpdateSessionId = session.Id,
                    CreatedAt = now.AddMinutes(-1), CompletedAt = now,
                });
        }

        WallCapture AddScan(Guid wallId, WallCaptureStatus status, string? error = null)
        {
            db.WallMembers.Add(new WallMember { WallId = wallId, UserId = memberId, Role = WallRole.Member });
            var scan = new WallCapture
            {
                WallId = wallId, CreatedByUserId = ownerId, GeometryMode = WallCaptureGeometryMode.Device, Status = status, Error = error,
            };
            db.WallCaptures.Add(scan);
            return scan;
        }
    }
}
