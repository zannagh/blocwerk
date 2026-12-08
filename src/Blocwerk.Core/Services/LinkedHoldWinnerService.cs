// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <inheritdoc cref="ILinkedHoldWinnerService"/>
public sealed class LinkedHoldWinnerService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    ILogger<LinkedHoldWinnerService> logger,
    IKioskContext? kioskContext = null) : ILinkedHoldWinnerService
{
    private const string Action = "Choosing the panel that wins for linked holds";

    /// <inheritdoc/>
    public async Task<LinkedHoldWinnerSetting> GetAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().FirstAsync(w => w.Id == wallId, ct);
        var cells = await LiveCellsAsync(db, wallId, ct);
        var chosen = wall.WinnerCell() is { } c && cells.Contains(c) ? c : ((int Col, int Row)?)null;
        return new LinkedHoldWinnerSetting(
            cells.Select((p, i) => new LinkedHoldPanelOption(p.Col, p.Row, i + 1)).ToList(),
            chosen,
            LinkedHoldSync.ResolveWinnerCell(null, cells));
    }

    /// <inheritdoc/>
    public async Task SetAsync(Guid wallId, (int Col, int Row)? cell, CancellationToken ct = default)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        if (cell is { } c && !(await LiveCellsAsync(db, wallId, ct)).Contains(c))
        {
            throw new UserFacingException("That panel is not part of this wall.");
        }

        var wall = await db.Walls.IgnoreQueryFilters().FirstAsync(w => w.Id == wallId, ct);
        wall.LinkedHoldWinnerCol = cell?.Col;
        wall.LinkedHoldWinnerRow = cell?.Row;
        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Wall {WallId}: panel that wins for linked holds set to {Cell} by {UserId}", wallId, cell, db.CurrentUserId);
    }

    private static async Task<List<(int Col, int Row)>> LiveCellsAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        (await db.WallPanels.AsNoTracking()
            .Where(p => p.WallId == wallId && p.Photo != null)
            .Select(p => new { p.Col, p.Row })
            .ToListAsync(ct))
        .Select(p => (p.Col, p.Row))
        .Distinct()
        .OrderBy(p => p.Row)
        .ThenBy(p => p.Col)
        .ToList();

    private async Task<BlocwerkDbContext> OpenForAdminAsync(Guid wallId, CancellationToken ct)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync(ct);
        try
        {
            db.CurrentUserId = user.Id;
            KioskGuard.EnsureNotKiosk(kioskContext, db, Action);
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, ct);
            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
