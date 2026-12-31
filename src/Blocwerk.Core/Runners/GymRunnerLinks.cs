// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>Which runners are attached to a gym.</summary>
internal static class GymRunnerLinks
{
    /// <summary>
    /// Takes the runners off the gym whose owner is no admin of it (any more), so that such a runner does not come back by
    /// itself. Call it after the gym's roles changed, in the same transaction. A job it holds there is released at its next
    /// call.
    /// </summary>
    public static Task DropOrphanedAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        db.GpuRunnerGyms
            .Where(g => g.GymId == gymId && !db.GymMembers.IgnoreQueryFilters()
                .Any(m => m.GymId == gymId && m.UserId == g.Runner.OwnerUserId && m.Role == GymRole.Admin))
            .ExecuteDeleteAsync(ct);
}
