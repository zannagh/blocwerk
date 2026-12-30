// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Telemetry;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public async Task<Wall> UpdateWallAsync(Guid wallId, string name, string? description, int? angle = null)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.Update", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for update by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            ProhibitedWordList.EnsureAllowedChange(name, wall.Name);
            ProhibitedWordList.EnsureAllowedChange(description, wall.Description);
            wall.Name = name;
            wall.Description = description;
            if (angle.HasValue)
            {
                wall.Angle = angle.Value;
            }

            await db.SaveChangesAsync();
            _logger.LogInformation("Wall {WallId} updated by {UserId}", wall.Id, user.Id);
            return wall;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task DeleteWallAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.Delete", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Irreversible and it takes the whole wall with it, so it is never done from the wall
            // tablet, whoever is picked on it.
            KioskGuard.EnsureNotKiosk(_kioskContext, db, "Deleting a wall");

            var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId && w.OwnerId == user.Id);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found or {UserId} is not owner for delete", wallId, user.Id);
                throw new InvalidOperationException("Wall not found or not owner");
            }

            db.Walls.Remove(wall);

            // The training photos made from the wall go with it. A file that stays is removed by the daily sweep.
            List<string?> trainingPhotos = [];
            await ClipsOfDeletedBoulders.SaveAsync(db, clipStorage, _logger, async () =>
                (_, trainingPhotos) = await TrainingWallConsents.EndAsync(db, wallId, DateTimeOffset.UtcNow, CancellationToken.None));
            trainingFiles?.TryDelete(trainingPhotos);
            _logger.LogInformation("Wall {WallId} deleted by {UserId}", wallId, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task SetMaintenanceAsync(Guid wallId, bool underMaintenance)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.SetMaintenance", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Owner or an Admin member may toggle update mode. Loading is filter-ignoring so an owner
            // without an explicit member row can still administer their own wall.
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                throw new InvalidOperationException("Wall not found");
            }

            wall.UnderMaintenance = underMaintenance;
            wall.MaintenanceByUserId = underMaintenance ? user.Id : null;
            await db.SaveChangesAsync();

            _logger.LogInformation(
                "Wall {WallId} update mode set to {State} by {UserId}", wallId, underMaintenance, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
