// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView;

/// <inheritdoc/>
public sealed class ScanViewService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IKioskContext? kioskContext = null,
    IKioskKeyValidator? kioskKeys = null,
    PublicOnlyDbContextFactory? publicReads = null) : IScanViewService
{
    /// <inheritdoc/>
    public async Task<ScanViewDocument?> GetPublicAsync(Guid wallId, CancellationToken ct = default)
    {
        if (publicReads is null || publicReads.Closed || kioskContext is { IsKiosk: true } || KioskViewing.IsVisitor(kioskContext))
        {
            return null;
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        if (await AssetAccessGate.DecideAsync(db, wallId, null, currentUserService, kioskContext, kioskKeys, ct, publicReads) != AssetAccess.Public)
        {
            return null;
        }

        // The live mesh decision needs update history, which stays closed on the public-only context.
        // Project only the live scan, then check the public grant again before handing it out.
        var view = await ScanViewReader.ReadAsync(db, wallId, ct, wholeTilesOnly: true);
        await using var check = publicReads.CreateDbContext();
        return view is not null && (await PublicWalls.GrantAsync(check, wallId, ct)).IsGranted ? view : null;
    }

    /// <inheritdoc/>
    public async Task<ScanViewDocument?> GetAsync(Guid wallId, CancellationToken ct = default)
    {
        Guid? userId;
        try
        {
            userId = (await currentUserService.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            // Nobody signed in: only a kiosk tablet with nobody picked can still be allowed.
            userId = null;
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        return await ScanViewAccess.AllowsAsync(db, wallId, userId, kioskContext, kioskKeys, ct)
            ? await ScanViewReader.ReadAsync(db, wallId, ct, wholeTilesOnly: kioskContext is { IsKiosk: true })
            : null;
    }
}
