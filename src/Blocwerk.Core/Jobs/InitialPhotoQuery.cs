// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Jobs;

/// <summary>Whether a wall's first photo still waits for its holds, for the wall page's line and the app's.</summary>
public static class InitialPhotoQuery
{
    /// <summary>
    /// Null when nothing is pending. Else whether a runner's job still works on the photo although this server's own search
    /// failed (<paramref name="locallyFailed"/>); false for a search that has not failed here.
    /// </summary>
    public static async Task<bool?> PendingAsync(BlocwerkDbContext db, Guid wallId, bool locallyFailed, CancellationToken ct)
    {
        var pending = db.WallPanels.Where(p => p.WallId == wallId && p.Col == 0 && p.Row == 0
            && p.Photo != null && p.PendingDetectionRevision == p.PhotoRevision
            && p.Generation == p.Wall.CurrentGeneration);
        var state = await pending.Select(p => new
        {
            Running = locallyFailed && db.RecognitionJobs.Any(j => j.WallId == p.WallId
                && (j.Kind == RecognitionKinds.DetectHolds || j.Kind == RecognitionKinds.OutlineHolds)
                && (j.Status == GpuJobStatus.Queued || j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running)),
        }).FirstOrDefaultAsync(ct);
        return state?.Running;
    }
}
