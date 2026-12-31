// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Changes to who runs a gym happen one after the other. Without this, a handover and a role change that both read the
/// roles first could leave the new owner a moderator, or without a role.
/// </summary>
internal static class GymRoleLock
{
    /// <summary>
    /// Holds the gyms' rows until the caller's transaction ends (a statement that changes nothing takes the row lock on
    /// both databases). Whatever was read before may be out of date by now: read the roles after this.
    /// </summary>
    /// <param name="db">A context inside a transaction.</param>
    /// <param name="gymIds">The gyms; taken in one order, so two callers never wait for each other.</param>
    /// <param name="ct">Cancellation.</param>
    public static async Task TakeAsync(BlocwerkDbContext db, IEnumerable<Guid> gymIds, CancellationToken ct = default)
    {
        foreach (var id in gymIds.Distinct().Order())
        {
            await HoldAsync(db, id, ct);
        }
    }

    /// <summary>
    /// <see cref="TakeAsync"/> for a change that saw the gym before it waited here: refused, as for a gym that does not
    /// exist, when it was deleted meanwhile.
    /// </summary>
    public static async Task TakeLiveAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        if (await HoldAsync(db, gymId, ct) == 0)
        {
            throw new InvalidOperationException(GymService.NotFoundMessage);
        }
    }

    // A deleted gym is filtered out: then no row is held.
    private static Task<int> HoldAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        db.Gyms.Where(g => g.Id == gymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.OwnerId, g => g.OwnerId), ct);
}
