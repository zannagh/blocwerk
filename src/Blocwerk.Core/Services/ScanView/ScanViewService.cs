// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView;

/// <inheritdoc/>
public sealed class ScanViewService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IKioskContext? kioskContext = null,
    IKioskKeyValidator? kioskKeys = null) : IScanViewService
{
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
            ? await ScanViewReader.ReadAsync(db, wallId, ct)
            : null;
    }
}
