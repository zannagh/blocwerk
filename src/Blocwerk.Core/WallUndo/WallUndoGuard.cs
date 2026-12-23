// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallUndo;

/// <summary>When an update can be undone.</summary>
internal static class WallUndoGuard
{
    public const string OtherUpdateMessage = "Another update of this wall has been started. Finish or discard it first.";

    public const string CaptureMessage = "A 3D capture of this wall is still being processed. Try again once it is done.";

    public const string ChangedMessage = "The wall changed in the meantime. Nothing was undone. Please check the list again.";

    /// <summary>How long after its confirm an update can be undone.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromDays(14);

    private static readonly WallCaptureStatus[] Working =
    [
        WallCaptureStatus.Queued, WallCaptureStatus.Detecting, WallCaptureStatus.Solving, WallCaptureStatus.Texturing,
        WallCaptureStatus.Splatting,
    ];

    private static readonly WallRefreshStatus[] OpenRefresh =
    [
        WallRefreshStatus.Uploading, WallRefreshStatus.Sorting, WallRefreshStatus.ReadyToStart,
        WallRefreshStatus.Running, WallRefreshStatus.ReadyToApply, WallRefreshStatus.Applying,
    ];

    /// <summary>The wall's latest update, when it is still the current version, has a full record and is young enough.</summary>
    public static async Task<WallUpdateRecord?> FindAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        // Past the filters: every caller has checked who asks, and an administrator of the installation is no member.
        var generation = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => (int?)w.CurrentGeneration).FirstOrDefaultAsync(ct);
        var record = await db.WallUpdateRecords.FirstOrDefaultAsync(
            r => r.WallId == wallId && r.ToGeneration == generation && r.UndoneAt == null && r.AfterJson != null, ct);
        return record is not null && DateTimeOffset.UtcNow - record.AppliedAt <= Limit ? record : null;
    }

    /// <summary>Whether the update brought the wall its first photos and holds: there is no earlier version, so no undo is offered.</summary>
    public static async Task<bool> IsFirstContentAsync(BlocwerkDbContext db, WallUpdateRecord record, CancellationToken ct) =>
        !await db.WallPanels.AnyAsync(p => p.WallId == record.WallId && p.Photo != null && p.Generation <= record.FromGeneration, ct)
        && !await db.Holds.AnyAsync(h => h.WallId == record.WallId && h.Generation <= record.FromGeneration, ct);

    /// <summary>Refuses while something else is about to change the wall or its 3D model.</summary>
    public static async Task EnsureQuietAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        if (await db.WallUpdateSessions.AnyAsync(s => s.WallId == wallId && s.Status == WallUpdateSessionStatus.Open, ct)
            || await db.WallRefreshes.AnyAsync(r => r.WallId == wallId && OpenRefresh.Contains(r.Status), ct)
            || await db.WallPanels.AnyAsync(p => p.WallId == wallId && p.StagedPhoto != null, ct))
        {
            throw new UserFacingException(OtherUpdateMessage);
        }

        if (await CaptureAtWorkAsync(db, wallId, ct))
        {
            throw new UserFacingException(CaptureMessage);
        }
    }

    /// <summary>Whether a photo capture is being processed or rendered again: it can still put a 3D model on the wall.</summary>
    public static async Task<bool> CaptureAtWorkAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        await db.WallCaptures.AnyAsync(c => c.WallId == wallId && Working.Contains(c.Status), ct)
        || await CaptureRedoMarks.AnyOnWallAsync(db, wallId, ct);
}
