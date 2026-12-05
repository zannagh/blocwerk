// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// The former "3D scan updates" wall setting (<see cref="IWallUpdateModeService"/>). Every wall takes 3D scans now, so it
/// always reads Scan, with the way back to panel photos open, and setting it changes nothing. It stays because the released
/// iPhone app (0.2) still reads and sets it; access is checked as before. The stored column is left as it is.
/// </summary>
public sealed class WallUpdateModeService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    ILogger<WallUpdateModeService> logger,
    IKioskContext? kioskContext = null) : IWallUpdateModeService
{
    /// <summary>The refusal once a scan had been applied; no longer raised, kept for the device route's mapping.</summary>
    public const string LockedMessage =
        "This wall has been moved onto a 3D scan. To go back to panel photos, start a panel update instead.";

    private const string Action = "Changing how this wall is updated";

    /// <summary>What every wall answers: it takes scans, and nothing ties it to them.</summary>
    public static readonly WallUpdateModeView Always = new(WallUpdateMode.Scan, CanSwitchToPanels: true);

    public async Task<WallUpdateModeView> GetAsync(Guid wallId)
    {
        await using var db = await OpenForAdminAsync(wallId);
        await LoadAsync(db, wallId);
        return Always;
    }

    public async Task<WallUpdateModeView> SetAsync(Guid wallId, WallUpdateMode mode)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        await using var db = await OpenForAdminAsync(wallId);
        await LoadAsync(db, wallId);
        logger.LogInformation("Wall {WallId}: update mode {Mode} asked by {UserId}; every wall takes scans, nothing changed", wallId, mode, db.CurrentUserId);
        return Always;
    }

    private static async Task<Wall> LoadAsync(BlocwerkDbContext db, Guid wallId) =>
        await db.Walls.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == wallId)
        ?? throw new UserFacingException("Wall not found");

    private async Task<BlocwerkDbContext> OpenForAdminAsync(Guid wallId)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync();
        try
        {
            db.CurrentUserId = user.Id;
            KioskGuard.EnsureNotKiosk(kioskContext, db, Action);
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);
            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
