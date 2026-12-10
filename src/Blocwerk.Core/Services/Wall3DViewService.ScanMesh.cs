// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.ScanView;

namespace Blocwerk.Core.Services;

/// <summary>The photo-real mesh: the wall's live scan mesh, for the viewers the photo magnifier shows it to.</summary>
public sealed partial class Wall3DViewService
{
    /// <summary>
    /// The live scan mesh, for a member and for the 3D view the app opened for one, or null: for a share link, a kiosk
    /// tablet (even with the wall's kiosk scan view on, which covers the photo viewer only), a guest or anyone else
    /// <see cref="ScanViewAccess"/> refuses (they keep the splat), and for a wall without one.
    /// </summary>
    private async Task<ScanViewMesh?> ScanMeshAsync(Guid wallId, string? shareToken, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(shareToken) || kioskContext is { IsKiosk: true })
        {
            return null;
        }

        // Nobody signed in still leaves the 3D view the app opened for a member: ScanViewAccess answers for that member.
        var userId = await CurrentUserIdOrEmptyAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        return await ScanViewAccess.AllowsAsync(db, wallId, userId == Guid.Empty ? null : userId, kioskContext, null, ct)
            ? await ScanViewReader.ReadMeshAsync(db, wallId, ct)
            : null;
    }
}
