// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>What a gym leaves to its climbers.</summary>
public sealed partial class GymService
{
    /// <inheritdoc />
    public async Task SetClimbersAddBouldersAsync(Guid gymId, bool allowed, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync("Changing a gym", ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        var gym = await GymForAsync(db, gymId, user.Id, adminsOnly: true, ct);
        if (gym.Members.FirstOrDefault(m => m.UserId == user.Id)?.Role != GymRole.Admin)
        {
            // An app admin passes the check above, but what climbers may do is the gym's own decision.
            throw new UnauthorizedAccessException($"User {user.Id} is no admin of gym {gymId}.");
        }

        if (gym.ClimbersAddBoulders == allowed)
        {
            return;
        }

        (gym.ClimbersAddBoulders, gym.UpdatedAt) = (allowed, DateTimeOffset.UtcNow);
        Log(db, gym, user.Id, allowed ? GymLogType.ClimbersMayAdd : GymLogType.ClimbersMayNotAdd, null, null);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
