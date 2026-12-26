// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public async Task<Hold> MarkHoldModifiedAsync(Guid holdId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.MarkHoldModified");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == holdId);
            if (hold == null)
            {
                _logger.LogWarning("Hold {HoldId} not found for mark-modified by {UserId}", holdId, user.Id);
                throw new HoldGoneException(holdId);
            }

            await WallAdminGuard.EnsureWallEditorAsync(db, hold.WallId, user.Id, CancellationToken.None);

            // Mirror image of RestoreBouldersForUnchangedHoldAsync: this (more central) panel is ground
            // truth for the same physical hold on more peripheral panels, so a CHANGED verdict has to
            // carry outward exactly as the UNCHANGED one already does. Without it a hold ends up flagged
            // on one panel and clean on its twin, and the editor's "a nearer-centre panel's verdict
            // carries to its overlap twins" is only half true.
            var flaggedHoldIds = await FlagHoldAndPeripheralTwinsAsync(db, hold);

            // The twins' boulders are flagged too. It is ONE physical hold that moved: whichever panel's
            // copy a boulder happens to reference (the reconciler can attach either), its geometry is
            // equally stale, and the restore path already un-flags boulders that reference any settled
            // twin — flagging only the clicked copy's boulders would make that inverse un-flag boulders
            // nothing ever flagged.
            var affectedBoulders = (await db.BoulderHolds
                .Where(bh => flaggedHoldIds.Contains(bh.HoldId))
                .Select(bh => bh.Boulder)
                .Where(b => !b.IsArchived)
                .ToListAsync())
                .DistinctBy(b => b.Id)
                .ToList();

            foreach (var b in affectedBoulders)
            {
                b.NeedsReview = true;
            }

            await HoldRevision.SaveUnlessGoneAsync(db, holdId);
            BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "modified");
            await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldMarkedModified,
                $"{affectedBoulders.Count} boulder(s) flagged for review");
            _logger.LogInformation("Hold {HoldId} on wall {WallId} marked modified by {UserId}, {ReviewCount} boulder(s) flagged for review", holdId, hold.WallId, user.Id, affectedBoulders.Count);
            return hold;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<int> RestoreBouldersForUnchangedHoldAsync(Guid holdId, CancellationToken ct = default)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.RestoreBouldersForUnchangedHold");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = user.Id;

            var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == holdId, ct);
            if (hold == null)
            {
                _logger.LogWarning("Hold {HoldId} not found for restore-unchanged by {UserId}", holdId, user.Id);
                throw new InvalidOperationException("Hold not found");
            }

            await WallAdminGuard.EnsureWallEditorAsync(db, hold.WallId, user.Id, ct);

            // Marking this hold unchanged confirms it did not move. On a big wall the same physical hold
            // also appears on more peripheral panels as linked twins, and this (more central) panel is
            // ground truth for them — settle those twins too so the verdict propagates from the centre
            // outward. clearedHolds = this hold plus those twins.
            var peripheralTwinIds = await GetPeripheralTwinIdsAsync(db, hold);
            var confirmedUnchanged = new HashSet<Guid>(peripheralTwinIds) { holdId };

            var clearedHolds = await db.Holds
                .Where(h => confirmedUnchanged.Contains(h.Id))
                .ToListAsync(ct);
            foreach (var cleared in clearedHolds)
            {
                cleared.KeptUnconfirmedGeneration = null;
                cleared.NeedsReview = false;
                cleared.MarkedChanged = false;
            }

            var (restored, skipped) = await RestoreWholeBouldersAsync(db, hold.WallId, confirmedUnchanged, ct);
            await db.SaveChangesAsync(ct);
            _logger.LogInformation(
                "Hold {HoldId} on wall {WallId} marked unchanged by {UserId}: {Restored} boulder(s) restored, {Skipped} skipped; {Twins} peripheral twin(s) settled",
                holdId, hold.WallId, user.Id, restored, skipped, peripheralTwinIds.Count);
            return restored;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Brings the historic boulders on the settled holds back to the wall: only a boulder that never lost a hold
    /// (<see cref="Boulder.LostHold"/>), whose holds are all on the wall as it is now, and none of them still under review.
    /// </summary>
    private static async Task<(int Restored, int Skipped)> RestoreWholeBouldersAsync(
        BlocwerkDbContext db, Guid wallId, HashSet<Guid> confirmedUnchanged, CancellationToken ct)
    {
        var candidates = await db.Boulders
            .Include(b => b.BoulderHolds)
            .Where(b => b.IsHistoric && b.BoulderHolds.Any(bh => confirmedUnchanged.Contains(bh.HoldId)))
            .ToListAsync(ct);
        if (candidates.Count == 0)
        {
            return (0, 0);
        }

        // Live, not only stored: the holds of a replaced photo stay in the database.
        var live = await (await LiveWallHolds.QueryAsync(db, wallId, ct))
            .Select(h => new { h.Id, h.NeedsReview })
            .ToListAsync(ct);

        // The query cannot see that the settled holds are settled: that is not saved yet.
        var sound = live.Where(h => !h.NeedsReview || confirmedUnchanged.Contains(h.Id)).Select(h => h.Id).ToHashSet();
        var restored = 0;
        foreach (var boulder in candidates.Where(b => !b.LostHold && b.BoulderHolds.All(bh => sound.Contains(bh.HoldId))))
        {
            boulder.IsHistoric = false;
            boulder.NeedsReview = false;
            restored++;
        }

        return (restored, candidates.Count - restored);
    }
}
