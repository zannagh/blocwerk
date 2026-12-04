// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// A boulder is saved only with holds of the wall as it is now. An editor, or the offline queue, that was open while the
/// wall was updated or an update was undone still names the replaced holds. Checked per hold, not by version number: a
/// panel that an update skipped is current with its older holds.
/// </summary>
public partial class BoulderService
{
    /// <summary>The refusal when a hold is no longer on the current wall.</summary>
    public const string WallChangedMessage =
        "The wall has changed since you opened this boulder, so some of its holds are no longer current. Nothing was saved. Open the boulder again and choose its holds again.";

    /// <summary>Throws when a hold is not live. A boulder in use keeps the holds it already has; a historic one must be moved over.</summary>
    /// <param name="db">The context.</param>
    /// <param name="wallId">The boulder's wall.</param>
    /// <param name="holds">The holds the boulder is being saved with.</param>
    /// <param name="saved">The boulder as stored, with its holds; null for a new one.</param>
    private static async Task EnsureHoldsCurrentAsync(BlocwerkDbContext db, Guid wallId, IEnumerable<Guid> holds, Boulder? saved = null)
    {
        var kept = saved is { IsHistoric: false } ? saved.BoulderHolds.Select(bh => bh.HoldId).ToHashSet() : [];
        var ids = holds.Where(id => !kept.Contains(id)).Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var live = await LiveWallHolds.QueryAsync(db, wallId);
        if (await live.CountAsync(h => ids.Contains(h.Id)) != ids.Count)
        {
            throw new UserFacingException(WallChangedMessage);
        }
    }

    /// <summary>
    /// For a new boulder. One that waited on a device while the wall changed is not refused, it would be lost there: it is
    /// saved as historic on the photo it was set on, and its setter moves it over by revising it.
    /// </summary>
    private static async Task EnsureCurrentOrKeepAsync(BlocwerkDbContext db, Boulder boulder, IReadOnlyCollection<Guid> holds, bool keepOnOldWall)
    {
        try
        {
            await EnsureHoldsCurrentAsync(db, boulder.WallId, holds);
        }
        catch (UserFacingException ex) when (keepOnOldWall && ex.Message == WallChangedMessage)
        {
            boulder.IsHistoric = true;
            boulder.Generation = await db.Holds.Where(h => holds.Contains(h.Id)).MaxAsync(h => h.Generation);
        }
    }
}
