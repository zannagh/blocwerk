// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>The reset of a section, by a person or by the plan.</summary>
internal static class SectionArchiving
{
    /// <summary>
    /// Archives what stands in the section and writes the gym's log entry, both with one time: by it the boulders are found
    /// again when the reset is undone. The caller holds the gym's lock and saves.
    /// </summary>
    /// <param name="db">The caller's context, inside a transaction.</param>
    /// <param name="section">The section, its gym and its name.</param>
    /// <param name="actorId">Who did it; empty for the plan.</param>
    /// <param name="createdBefore">Only what was added before this; null for everything.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many boulders went. None writes no entry.</returns>
    public static async Task<int> ArchiveAsync(
        BlocwerkDbContext db, (Guid GymId, Guid Id, string Name) section, Guid actorId, DateTimeOffset? createdBefore, CancellationToken ct)
    {
        var boulders = db.Boulders.IgnoreQueryFilters().Where(b => b.WallId == section.Id && !b.IsArchived);
        if (createdBefore is { } before)
        {
            boulders = boulders.Where(b => b.CreatedAt < before);
        }

        var standing = await boulders.ToListAsync(ct);
        if (standing.Count == 0)
        {
            return 0;
        }

        var now = DateTimeOffset.UtcNow;
        standing.ForEach(b => (b.IsArchived, b.ArchivedAt) = (true, now));
        var details = $"{standing.Count} boulders in {section.Name}";
        db.GymLog.Add(new GymLogEntry { GymId = section.GymId, ActorId = actorId, Type = GymLogType.SectionReset, Details = details, Timestamp = now });
        return standing.Count;
    }

    /// <summary>Takes the section's date off, at once: a reset by hand, or its undo, ends the plan for it.</summary>
    public static Task DropDateAsync(BlocwerkDbContext db, Guid sectionId, CancellationToken ct) =>
        db.SectionResetPlans.Where(p => p.SectionId == sectionId).ExecuteDeleteAsync(ct);
}
