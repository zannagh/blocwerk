// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Blocwerk.Core.Data;

/// <summary>
/// Counts <see cref="Activity.Revision"/> up for every saved change; bulk updates have to do it themselves. The revision is
/// the activity's concurrency token: a save that lost to a newer revision (a phone's Health write in between) is rebased
/// onto the stored row and tried again, so its own changes land on top and the revision only ever grows.
/// </summary>
internal static class ActivityRevision
{
    /// <summary>How often one save is tried before the conflict is the caller's.</summary>
    public const int Attempts = 3;

    public static void Apply(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries<Activity>().Where(e => e.State == EntityState.Modified).ToList())
        {
            entry.Entity.Revision = entry.Property(a => a.Revision).OriginalValue + 1;
        }
    }

    /// <summary>
    /// True when every conflicting row is an activity, or a hold whose edit named no revision, that still exists: the stored values become the originals, and the
    /// columns this save did not change take them too, so the retry writes only what it changed.
    /// </summary>
    public static async Task<bool> RebaseAsync(DbUpdateConcurrencyException conflict, CancellationToken ct)
    {
        if (!Rebasable(conflict))
        {
            return false;
        }

        foreach (var entry in conflict.Entries)
        {
            if (!Rebase(entry, await entry.GetDatabaseValuesAsync(ct)))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc cref="RebaseAsync"/>
    public static bool Rebase(DbUpdateConcurrencyException conflict) =>
        Rebasable(conflict) && conflict.Entries.All(entry => Rebase(entry, entry.GetDatabaseValues()));

    private static bool Rebasable(DbUpdateConcurrencyException conflict) =>
        conflict.Entries.Count > 0
        && conflict.Entries.All(e => (e.Entity is Activity || HoldRevision.Rebasable(e)) && e.State is EntityState.Modified or EntityState.Deleted);

    private static bool Rebase(EntityEntry entry, PropertyValues? stored)
    {
        if (stored is null)
        {
            return false;
        }

        // Taken first: a new original that differs from the current value marks the column modified.
        var changed = entry.Properties.Where(p => p.IsModified).Select(p => p.Metadata).ToHashSet();
        foreach (var property in entry.Properties)
        {
            var value = stored[property.Metadata];
            var mine = changed.Contains(property.Metadata);
            if (!mine)
            {
                property.CurrentValue = value;
            }

            property.OriginalValue = value;
            property.IsModified = mine;
        }

        return true;
    }
}
