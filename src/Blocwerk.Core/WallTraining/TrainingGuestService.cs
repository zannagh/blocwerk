// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// What happens to guests: a visit keeps them, signing in moves their photos to the account, and 30 days without a
/// visit deletes them.
/// </summary>
public sealed partial class TrainingGuestService(
    RootDbContextFactory dbContextFactory,
    TrainingFileStore store,
    ILogger<TrainingGuestService> logger,
    TimeProvider? time = null)
{
    // A visit is not written again and again while somebody works.
    private static readonly TimeSpan VisitStep = TimeSpan.FromHours(1);
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>Records a visit; false when there is no such guest (any more).</summary>
    public async Task<bool> VisitAsync(string secret, CancellationToken ct = default)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var guest = await TrainingGuests.FindAsync(db, secret, ct);
        var now = clock.GetUtcNow();
        if (guest is null || now - guest.LastSeenAt >= TrainingGuests.KeptFor)
        {
            return false;
        }

        if (now - guest.LastSeenAt >= VisitStep)
        {
            await db.TrainingGuests.Where(g => g.Id == guest.Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.LastSeenAt, now), ct);
        }

        return true;
    }

    /// <summary>How many photos the browser's guest holds; null when there is no such guest.</summary>
    public async Task<int?> PhotoCountAsync(string secret, CancellationToken ct = default)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var guest = await TrainingGuests.FindAsync(db, secret, ct);
        return guest is null ? null : await db.TrainingProjects.CountAsync(p => p.OwnerGuestId == guest.Id, ct);
    }

    /// <summary>
    /// Moves every photo of the browser's guest to the account, past its limit if need be, and ends the guest. Returns
    /// how many moved. The caller makes sure that this is the person's own browser session.
    /// </summary>
    public async Task<int> TakeOverAsync(string secret, Guid userId, CancellationToken ct = default)
    {
        await using var db = dbContextFactory.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var guest = await TrainingGuests.FindAsync(db, secret, ct);
        if (guest is null)
        {
            return 0;
        }

        // The guest's row first: an upload that writes it at this moment is waited for, and then moved along.
        var now = clock.GetUtcNow();
        await db.TrainingGuests.Where(g => g.Id == guest.Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.LastSeenAt, now), ct);
        var moved = await db.TrainingProjects.Where(p => p.OwnerGuestId == guest.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.OwnerUserId, userId).SetProperty(p => p.OwnerGuestId, (Guid?)null), ct);
        await db.TrainingGuests.Where(g => g.Id == guest.Id).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Wall Training: {Count} photos of a visitor moved to account {UserId}.", moved, userId);
        return moved;
    }
}
