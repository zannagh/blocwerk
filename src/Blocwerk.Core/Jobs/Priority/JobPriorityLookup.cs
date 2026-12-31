// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Jobs.Priority;

/// <summary>A job's priority: the highest of who asked for it, the wall's owner and the owner of its gym.</summary>
public static class JobPriorityLookup
{
    /// <summary>The priority of a job on <paramref name="wallId"/> asked for by <paramref name="requestedBy"/> (null: nobody known).</summary>
    public static async Task<int> ForAsync(BlocwerkDbContext db, Guid wallId, Guid? requestedBy, CancellationToken ct)
    {
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.Id == wallId)
            .Select(w => new { w.OwnerId, w.GymId }).FirstOrDefaultAsync(ct);
        var gymOwner = wall?.GymId is { } gymId
            ? await db.Gyms.IgnoreQueryFilters().AsNoTracking().Where(g => g.Id == gymId).Select(g => (Guid?)g.OwnerId).FirstOrDefaultAsync(ct)
            : null;
        Guid[] ids = [.. new[] { requestedBy, wall?.OwnerId, gymOwner }.OfType<Guid>().Distinct()];
        var people = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => ids.Contains(u.Id) && u.DeletedAt == null)
            .Select(u => new { u.Role, u.JobPriority }).ToListAsync(ct);
        return people.Count == 0 ? JobPriority.Min : people.Max(p => JobPriority.Effective(p.Role, p.JobPriority));
    }
}
