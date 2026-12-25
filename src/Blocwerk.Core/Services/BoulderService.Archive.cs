// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Telemetry;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class BoulderService
{
    public async Task DeleteBoulderAsync(Guid boulderId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.Delete");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var boulder = await db.Boulders
                .Include(b => b.Setters)
                .FirstOrDefaultAsync(b => b.Id == boulderId);
            if (boulder == null)
            {
                _logger.LogWarning("Delete failed: boulder {BoulderId} not found for user {UserId}", boulderId, user.Id);
                throw new InvalidOperationException("Boulder not found");
            }

            // Same authority as archive and grade-proposal accept/reject: creator, any setter, or a
            // wall admin. Deleting is the one irreversible member of that family, so it may not be
            // the one action every signed-in account in the installation can reach by guessing an id.
            if (!await CanManageBoulderAsync(db, boulder, user.Id))
            {
                _logger.LogWarning(
                    "Delete rejected: user {UserId} may not delete boulder {BoulderId} on wall {WallId}",
                    user.Id, boulderId, boulder.WallId);
                throw new InvalidOperationException("Only the creator, a setter, or a wall admin can delete a boulder");
            }

            db.Boulders.Remove(boulder);
            await ClipsOfDeletedBoulders.SaveAsync(db, clipStorage, _logger);
            BlocwerkMetrics.RecordBoulderDeleted(boulder.WallId);
            _logger.LogInformation(
                "Boulder {BoulderId} deleted from wall {WallId} by {UserId}",
                boulderId, boulder.WallId, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task ArchiveBoulderAsync(Guid boulderId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.Archive");
        try
        {
            await SetArchivedAsync(boulderId, true);
            _logger.LogInformation("Boulder {BoulderId} archived", boulderId);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task UnarchiveBoulderAsync(Guid boulderId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.Unarchive");
        try
        {
            await SetArchivedAsync(boulderId, false);
            _logger.LogInformation("Boulder {BoulderId} unarchived", boulderId);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    private async Task SetArchivedAsync(Guid boulderId, bool archived)
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        await using var wallVersion = await WallVersionLock.ShareForBoulderAsync(db, boulderId);

        var boulder = await db.Boulders
                          .Include(b => b.Setters)
                          .FirstOrDefaultAsync(b => b.Id == boulderId)
                      ?? throw new InvalidOperationException("Boulder not found");

        if (!await CanManageBoulderAsync(db, boulder, user.Id))
        {
            throw new UserFacingException("Only the creator, a setter, or a wall admin can archive a boulder");
        }

        if (archived && !BoulderArchiving.Allows(boulder))
        {
            throw new UserFacingException(BoulderArchiving.RefusedMessage);
        }

        if (!archived && boulder.IsArchived && await LostItsHoldsAsync(db, boulder))
        {
            // As the update would have made it, had it not been in the archive: revised onto the new holds.
            boulder.IsHistoric = true;
            boulder.NeedsReview = false;
        }

        boulder.IsArchived = archived;
        boulder.ArchivedAt = archived ? DateTimeOffset.UtcNow : null;
        boulder.ArchivedByUpdate = false;
        await db.SaveChangesAsync();
        if (wallVersion is not null)
        {
            await wallVersion.CommitAsync();
        }
    }

    /// <summary>
    /// Whether a hold of this boulder is no longer one of the wall's. The updates leave archived boulders alone, so one
    /// archived while it was not historic still has the holds of its day when it comes back.
    /// </summary>
    private static async Task<bool> LostItsHoldsAsync(BlocwerkDbContext db, Boulder boulder)
    {
        if (boulder.IsHistoric || boulder.IsDraft)
        {
            return false;
        }

        var live = await LiveWallHolds.QueryAsync(db, boulder.WallId);
        return await db.BoulderHolds.AnyAsync(bh => bh.BoulderId == boulder.Id && !live.Any(h => h.Id == bh.HoldId));
    }

    /// <summary>
    /// The ONE authority rule for acting on somebody else's boulder: its creator, any of its
    /// setters, or an admin of its wall. Publish, rename, revise,
    /// archive and delete all use it (its grade: <see cref="GradeDeciders"/>), so a boulder can never end up with an action only one of those roles can
    /// reach.
    /// </summary>
    /// <remarks>
    /// A creator-only rule wedges permanently on a Ghost boulder: nobody signs in as the Ghost row,
    /// so the creator branch is false for every human being. That left an unattended-kiosk
    /// boulder that could never be archived when the gym reset the wall.
    /// <para>
    /// <paramref name="boulder"/> must have its <see cref="Boulder.Setters"/> loaded; the wall-admin
    /// branch runs against the DB and carries the kiosk foreign-wall check with it.
    /// </para>
    /// </remarks>
    private static async Task<bool> CanManageBoulderAsync(BlocwerkDbContext db, Boulder boulder, Guid userId)
    {
        if (boulder.CreatedByUserId == userId)
        {
            return true;
        }

        if (boulder.Setters.Any(s => s.UserId == userId))
        {
            return true;
        }

        return await WallAdminGuard.IsWallAdminAsync(db, boulder.WallId, userId, CancellationToken.None);
    }
}
