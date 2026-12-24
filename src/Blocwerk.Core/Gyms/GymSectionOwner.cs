// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>The owner of a gym's sections is the gym's owner, always: whatever hands a gym over calls this in the same transaction.</summary>
internal static class GymSectionOwner
{
    /// <summary>Makes <paramref name="ownerId"/> the owner of every section of the gym, archived ones included.</summary>
    /// <param name="db">The caller's context, in its transaction.</param>
    /// <param name="gymId">The gym.</param>
    /// <param name="ownerId">The gym's owner from now on.</param>
    /// <param name="ct">Cancellation.</param>
    public static Task FollowAsync(BlocwerkDbContext db, Guid gymId, Guid ownerId, CancellationToken ct = default) =>
        db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId && w.Kind == WallKind.Section && w.OwnerId != ownerId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.OwnerId, ownerId), ct);
}
