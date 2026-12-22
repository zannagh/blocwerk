// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// What is left of the TopLogger import for a person: they can remove the connection they stored, tokens included, and the
/// climbs it brought, also when the connection is long gone. Never from a wall tablet: the climbs cannot be imported again.
/// </summary>
public sealed class StoredTopLoggerService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ILogger<StoredTopLoggerService> logger,
    IKioskContext? kiosk = null)
{
    /// <summary>What is stored for the person.</summary>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The connection and the number of climbs.</returns>
    public async Task<StoredTopLoggerData> GetAsync(Guid userId, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        return new StoredTopLoggerData(
            await db.TopLoggerConnections.AnyAsync(c => c.UserId == userId, ct),
            await db.ExternalAscents.CountAsync(a => a.UserId == userId && a.Source == ExternalSource.TopLogger, ct));
    }

    /// <summary>Removes the person's connection, if there is one, and its tokens.</summary>
    /// <param name="userId">The person.</param>
    /// <param name="deleteClimbs">Whether the climbs it brought go too, with the grades the person gave them.</param>
    /// <param name="ct">Cancels the removal.</param>
    /// <returns>A task.</returns>
    public async Task RemoveAsync(Guid userId, bool deleteClimbs, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        KioskGuard.EnsureNotKiosk(kiosk, db, "Removing the TopLogger import");
        db.CurrentUserId = userId;
        if (deleteClimbs)
        {
            var imported = db.ExternalAscents.Where(a => a.UserId == userId && a.Source == ExternalSource.TopLogger);
            await FeedBulkWrite.RunAsync(
                db,
                "toplogger-disconnect",
                () => imported.ExecuteDeleteAsync(ct),
                deleted => deleted > 0 ? [FeedBulkRows.TicksResync(userId)] : [],
                logger,
                ct);

            // Everything imported goes, so the ids of climbs deleted one by one and the grades given by hand go too.
            await db.DeletedExternalAscents.Where(a => a.UserId == userId && a.Source == ExternalSource.TopLogger).ExecuteDeleteAsync(ct);
            await db.UserGradeMappings.Where(m => m.UserId == userId).ExecuteDeleteAsync(ct);
        }

        await db.TopLoggerConnections.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
    }
}
