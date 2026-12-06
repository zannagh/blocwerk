// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>The wall admin's switch for the scan view on the wall's kiosk tablet.</summary>
public partial class WallService
{
    /// <inheritdoc />
    public async Task SetKioskScanViewAsync(Guid wallId, bool shown)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.SetKioskScanView", wallId);
        try
        {
            // A kiosk session must not be able to grant its own tablet the scan imagery. The service guard is the real
            // gate; the card is also hidden on a tablet.
            KioskGuard.EnsureNotKiosk(_kioskContext, "Changing whether the kiosk shows the scan view");

            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == wallId)
                ?? throw new InvalidOperationException("Wall not found");
            wall.ShowScanViewOnKiosk = shown;
            await db.SaveChangesAsync();

            _logger.LogInformation("Wall {WallId} kiosk scan view set to {State} by {UserId}", wallId, shown, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
