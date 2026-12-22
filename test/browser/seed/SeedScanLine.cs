// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>Three walls without a photo, each with its first 3D scan in another state, and a plain member on all of them.</summary>
internal static class SeedScanLine
{
    public static void Add(BlocwerkDbContext db, Guid ownerId, Guid memberId, Guid runs, Guid model, Guid failed)
    {
        AddScan(runs, WallCaptureStatus.Processing);
        AddScan(model, WallCaptureStatus.ModelProposed);
        AddScan(failed, WallCaptureStatus.ProcessingFailed, "A photo could not be placed on the scan");

        void AddScan(Guid wallId, WallCaptureStatus status, string? error = null)
        {
            db.WallMembers.Add(new WallMember { WallId = wallId, UserId = memberId, Role = WallRole.Member });
            db.WallCaptures.Add(new WallCapture
            {
                WallId = wallId, CreatedByUserId = ownerId, GeometryMode = WallCaptureGeometryMode.Device, Status = status, Error = error,
            });
        }
    }
}
