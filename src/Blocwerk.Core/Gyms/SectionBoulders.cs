// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>What the two report queues, the gym's and the app admins', do with a reported boulder of a section.</summary>
internal static class SectionBoulders
{
    /// <summary>Archives the boulder, as others logged there. Does nothing for one that is archived or gone, or that is on a wall.</summary>
    /// <param name="db">A context that may write in the section; the caller has checked who asks.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it is archived.</returns>
    public static async Task ArchiveAsync(BlocwerkDbContext db, Guid boulderId, CancellationToken ct)
    {
        var boulder = await db.Boulders.IgnoreQueryFilters().FirstOrDefaultAsync(
            b => b.Id == boulderId && !b.IsArchived && db.Walls.IgnoreQueryFilters().Any(w => w.Id == b.WallId && w.Kind == WallKind.Section), ct);
        if (boulder is null)
        {
            return;
        }

        boulder.IsArchived = true;
        boulder.ArchivedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
