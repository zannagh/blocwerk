// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.HoldScans;

/// <summary>What the signed-in person does with their own hold scans. Nobody else's are ever reached.</summary>
public sealed class HoldScanService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    HoldScanRemover remover,
    IKioskContext? kioskContext = null,
    IApiKeySessionContext? apiKeySession = null)
{
    /// <summary>Deletes the person's own scan; twice is fine.</summary>
    /// <returns>False when the person has no scan of this id.</returns>
    public async Task<bool> DeleteAsync(Guid scanId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        KioskGuard.EnsureNotKiosk(kioskContext, db, "Deleting a hold scan");
        ApiKeySessionGuard.EnsureNotApiKeySession(apiKeySession);
        var user = await currentUserService.GetCurrentUserAsync();

        // By owner and id, so that another person's scan answers as one there is not.
        var mine = db.HoldScans.Where(s => s.UserId == user.Id && s.Id == scanId);
        if (await HoldScanRows.MarkDeletedAsync(mine, ct) == 0)
        {
            return false;
        }

        await remover.FinishAsync(user.Id, ct);
        return true;
    }
}
