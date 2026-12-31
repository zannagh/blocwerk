// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Inventory;

/// <summary>
/// The Server inventory page's read. Who may see it is the wall page's rule (<see cref="WallService.GetWallAsync"/> and
/// <see cref="WallService.GetWallByShareTokenAsync"/>): a member through the wall's query filter, anybody holding the
/// wall's share token, and with nobody signed in a kiosk tablet or a visitor on its own wall only; update mode hides it
/// from everyone but the admin who turned it on. What it shows is the holds and wall documents, built as the offline
/// client gets them, so the page and the client show the same products, pictures and links.
/// </summary>
public sealed class WallHoldInventoryReader(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUser,
    IKioskContext kioskContext) : IWallHoldInventoryReader
{
    /// <inheritdoc />
    public async Task<WallHoldInventoryRead> ReadAsync(Guid wallId, string? shareToken, CancellationToken ct = default)
    {
        var shared = !string.IsNullOrEmpty(shareToken);
        var viewer = await ViewerAsync(wallId, shared);
        if (viewer is null)
        {
            return WallHoldInventoryRead.Refused(WallHoldInventoryStatus.SignIn);
        }

        if (KioskViewing.ViewableWallId(kioskContext) is { } only && only != wallId)
        {
            return WallHoldInventoryRead.Refused(WallHoldInventoryStatus.NotFound);
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var wall = await FindAsync(db, wallId, shared ? shareToken : null, viewer.Value, ct);
        if (wall is null)
        {
            return WallHoldInventoryRead.Refused(WallHoldInventoryStatus.NotFound);
        }

        if (wall.UnderMaintenance && wall.MaintenanceByUserId != viewer.Value)
        {
            return WallHoldInventoryRead.Refused(WallHoldInventoryStatus.BeingUpdated);
        }

        var holds = await HoldsDocumentBuilder.BuildAsync(db, wallId, ct);
        var document = await WallDocumentBuilder.BuildAsync(db, wallId, ct);
        if (holds is null || document is null)
        {
            return WallHoldInventoryRead.Refused(WallHoldInventoryStatus.NotFound);
        }

        var editor = !shared && !kioskContext.IsKiosk && (wall.OwnerId == viewer.Value || wall.Role is WallRole.Admin or WallRole.Moderator
            || await Access.GymWallAccess.RoleAsync(db, wallId, viewer.Value, ct) is not null);
        return new WallHoldInventoryRead(WallHoldInventoryStatus.Shown, wall.Name, editor, holds, document.Panels);
    }

    // On a share link only the token decides, signed in or not, as on the wall page (membership adds nothing there but
    // the update-mode check). Without one, the query filter decides for a signed-in user; with nobody signed in only a
    // tablet or a visit of this very wall reads, as Guid.Empty (the filter's anonymous viewer). Null: sign in first.
    private async Task<Guid?> ViewerAsync(Guid wallId, bool shared)
    {
        try
        {
            return (await currentUser.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException) when (shared || KioskViewing.AllowsAnonymousViewOf(kioskContext, wallId))
        {
            return Guid.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<WallHoldInventoryWall?> FindAsync(BlocwerkDbContext db, Guid wallId, string? shareToken, Guid viewerId, CancellationToken ct)
    {
        // The share-token read is the wall page's GetWallByShareTokenAsync: as nobody, so the token alone decides.
        db.CurrentUserId = shareToken is null ? viewerId : Guid.Empty;
        var walls = db.Walls.AsNoTracking().Where(w => w.Id == wallId);
        if (shareToken is not null)
        {
            walls = walls.SharedWith(shareToken);
        }

        return await walls
            .Select(w => new WallHoldInventoryWall(
                w.Name,
                w.OwnerId,
                w.UnderMaintenance,
                w.MaintenanceByUserId,
                w.Members.Where(m => m.UserId == viewerId).Select(m => (WallRole?)m.Role).FirstOrDefault()))
            .FirstOrDefaultAsync(ct);
    }
}
