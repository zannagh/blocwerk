// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Telemetry;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class BoulderService
{
    public async Task<Boulder> PublishBoulderAsync(Guid boulderId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.Publish");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await using var wallVersion = await WallVersionLock.ShareForBoulderAsync(db, boulderId);

            var boulder = await db.Boulders
                .Include(b => b.BoulderHolds)
                .Include(b => b.Setters)
                .FirstOrDefaultAsync(b => b.Id == boulderId);
            if (boulder == null)
            {
                _logger.LogWarning("Publish failed: boulder {BoulderId} not found for user {UserId}", boulderId, user.Id);
                throw new InvalidOperationException("Boulder not found");
            }

            // The creator, any of the boulder's setters, and any wall admin may publish the draft.
            var isCreator = boulder.CreatedByUserId == user.Id;
            var isSetter = boulder.Setters.Any(s => s.UserId == user.Id);
            if (!isCreator && !isSetter
                && !await WallAdminGuard.IsWallAdminAsync(db, boulder.WallId, user.Id, CancellationToken.None))
            {
                _logger.LogWarning(
                    "Publish denied: user {UserId} is neither creator {OwnerUserId}, a setter, nor an admin of boulder {BoulderId}",
                    user.Id, boulder.CreatedByUserId, boulderId);
                throw new UserFacingException("Only the creator, a setter, or a wall admin can publish a boulder");
            }

            if (!boulder.IsDraft)
            {
                return boulder;
            }

            if (boulder.BoulderHolds.Count == 0)
            {
                _logger.LogWarning("Publish rejected: boulder {BoulderId} has no holds", boulderId);
                throw new UserFacingException("Select at least one hold before publishing");
            }

            // Checked without the stored-holds exception: a draft goes live only on the wall as it is now.
            await EnsureHoldsCurrentAsync(db, boulder.WallId, boulder.BoulderHolds.Select(bh => bh.HoldId));

            boulder.IsDraft = false;
            boulder.PublishedAt = DateTimeOffset.UtcNow;

            var wallGeneration = await db.Walls
                .Where(w => w.Id == boulder.WallId)
                .Select(w => (int?)w.CurrentGeneration)
                .FirstOrDefaultAsync();
            if (wallGeneration is { } generation)
            {
                boulder.Generation = generation;
            }

            await db.SaveChangesAsync();
            if (wallVersion is not null)
            {
                await wallVersion.CommitAsync();
            }

            _logger.LogInformation(
                "Boulder {BoulderId} published on wall {WallId} by {UserId}",
                boulderId, boulder.WallId, user.Id);

            await _activityLogService.LogAsync(boulder.WallId, boulderId, ActivityType.BoulderCreated, boulder.Name);

            // The draft has just gone live (the !IsDraft early return above means we only reach here
            // on the draft->live transition), so this is the single notify for a boulder that was
            // created as a draft and published later.
            if (_pushNotificationService is not null)
            {
                await _pushNotificationService.NotifyBoulderAddedAsync(boulder.WallId, boulderId, user.Id);
            }

            return boulder;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
