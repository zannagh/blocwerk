// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>"Only our own runners" for every wall of a gym.</summary>
public sealed partial class GymService
{
    /// <inheritdoc />
    public async Task SetOnlyOwnRunnersAsync(Guid gymId, bool only, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync("Changing a gym", ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        var gym = await GymForAsync(db, gymId, user.Id, adminsOnly: true, ct);
        if (gym.OnlyOwnRunners == only)
        {
            return;
        }

        (gym.OnlyOwnRunners, gym.UpdatedAt) = (only, DateTimeOffset.UtcNow);
        Log(db, gym, user.Id, only ? GymLogType.OnlyOwnRunnersOn : GymLogType.OnlyOwnRunnersOff, null, null);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
