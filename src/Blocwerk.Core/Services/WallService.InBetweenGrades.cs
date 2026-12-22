// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// The switch for in-between grades. A moderator may use it, unlike every other wall setting, so it has a method of its own
/// and the settings save keeps its stricter check.
/// </summary>
public partial class WallService
{
    /// <inheritdoc />
    public async Task SetInBetweenGradesAsync(Guid wallId, bool allowed)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.SetInBetweenGrades", wallId);
        try
        {
            KioskGuard.EnsureNotKiosk(_kioskContext, "Changing the grades of a wall");

            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallEditorAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == wallId)
                ?? throw new InvalidOperationException("Wall not found");
            wall.AllowInBetweenGrades = allowed;
            await db.SaveChangesAsync();

            _logger.LogInformation("Wall {WallId} in-between grades set to {State} by {UserId}", wallId, allowed, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
