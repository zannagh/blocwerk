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
    public async Task DeleteHoldAsync(Guid holdId)
    {
        await DeleteHoldRetiringAsync(holdId);
    }

    public async Task<IReadOnlyList<RetiredBoulder>> DeleteHoldRetiringAsync(Guid holdId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.DeleteHold");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == holdId);
            if (hold == null)
            {
                _logger.LogWarning("Hold {HoldId} not found for delete by {UserId}", holdId, user.Id);
                throw new HoldGoneException(holdId);
            }

            await WallAdminGuard.EnsureWallEditorAsync(db, hold.WallId, user.Id, CancellationToken.None);

            // Everything that references the hold with a Restrict FK — boulder memberships (each
            // active boulder is flagged historic), panel links, and the cross-generation lineage
            // rows, which are tombstoned rather than destroyed.
            var retired = new List<Boulder>();
            var historicCount = await HoldDeletion.PrepareHoldForDeleteAsync(db, holdId, retired: retired);

            db.Holds.Remove(hold);

            // A named batch, so the delete is findable in the journal for a later revert instead of
            // landing in an anonymous adhoc batch.
            using (_changeJournal?.BeginBatch("hold-delete", ChangeJournalScopeKind.Wall, hold.WallId))
            {
                await HoldRevision.SaveUnlessGoneAsync(db, holdId);
            }

            BlocwerkMetrics.RecordHoldDeleted(hold.WallId);
            await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldDeleted);
            _logger.LogInformation("Hold {HoldId} on wall {WallId} deleted by {UserId}, {HistoricCount} boulder(s) made historic", holdId, hold.WallId, user.Id, historicCount);
            return retired.Select(b => new RetiredBoulder(b.Id, b.Name)).ToList();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
