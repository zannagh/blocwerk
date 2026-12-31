// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <content>What an app admin does with a newly opened gym; of two at once, one wins and the other is told.</content>
public sealed partial class GymService
{
    /// <inheritdoc />
    public async Task MarkLookedAtAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, _, admin) = await AsAppAdminAsync(gymId, "Looking at a new gym", ct);
        await using var held = db;
        await ClaimNewAsync(db, gymId, admin, ct);
    }

    /// <inheritdoc />
    public async Task HideNewAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, gym, admin) = await AsAppAdminAsync(gymId, "Hiding a gym", ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeLiveAsync(db, gymId, ct);
        await db.Entry(gym).ReloadAsync(ct);
        if (gym.IsHidden)
        {
            throw new UserFacingException(AlreadyLookedAtMessage);
        }

        await ClaimNewAsync(db, gymId, admin, ct);
        gym.IsHidden = true;
        Log(db, gym, admin, GymLogType.Hidden, null, null);
        await GymWallRevocation.RecordAsync(db, gymId, ct);
        await SaveAndCloseWallsAsync(db, gymId, transaction, ct);
        logger.LogWarning("Gym {GymId} hidden by {AdminId}", gymId, admin);
    }

    // Only a gym still waiting.
    private static async Task ClaimNewAsync(BlocwerkDbContext db, Guid gymId, Guid admin, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var marked = await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId && g.LookedAtAt == null && !g.IsHidden)
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.LookedAtAt, now).SetProperty(g => g.LookedAtById, admin), ct);
        if (marked == 0)
        {
            throw new UserFacingException(AlreadyLookedAtMessage);
        }
    }
}
