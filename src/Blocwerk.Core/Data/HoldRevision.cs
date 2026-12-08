// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Blocwerk.Core.Data;

/// <summary>
/// Counts <see cref="Hold.Revision"/> up for every saved change to what the hold editors show. Measurements, fingerprints
/// and other background columns do not count, so a job refreshing them never makes an editor's copy stale.
/// </summary>
internal static class HoldRevision
{
    private static readonly HashSet<string> Edited =
    [
        nameof(Hold.X),
        nameof(Hold.Y),
        nameof(Hold.Radius),
        nameof(Hold.ShapePoints),
        nameof(Hold.ShapeControlPoints),
        nameof(Hold.Name),
        nameof(Hold.Color),
        nameof(Hold.ProposedColor),
        nameof(Hold.Category),
        nameof(Hold.Material),
        nameof(Hold.HandType),
        nameof(Hold.IsOnKickboard),
        nameof(Hold.NeedsReview),
        nameof(Hold.IsVirtual),
        nameof(Hold.StackedOnHoldId),
        nameof(Hold.WallPanelId),
    ];

    /// <summary>True for <see cref="Hold.Revision"/>, which the change journal leaves out of its updates.</summary>
    public static bool IsCounter(Type entity, string property) =>
        entity == typeof(Hold) && property == nameof(Hold.Revision);

    /// <summary>Counts up the revision of every modified hold whose edited state changed.</summary>
    public static void Apply(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries<Hold>().Where(e => e.State == EntityState.Modified && Changes(e)).ToList())
        {
            entry.Entity.Revision = entry.Property(h => h.Revision).OriginalValue + 1;
        }
    }

    /// <summary>
    /// Refuses <paramref name="edit"/>, already applied to the tracked <paramref name="hold"/> and not saved, when it was
    /// made on an older revision and changes the hold (or its base). An edit that changes nothing is a resend of one that
    /// landed, and passes.
    /// </summary>
    public static void EnsureCurrent(BlocwerkDbContext db, Hold hold, HoldEdit edit)
    {
        if (edit.ExpectedRevision is not { } expected || expected == hold.Revision)
        {
            return;
        }

        var restacks = edit.StackedOn.HasValue && edit.StackedOn.Value != hold.StackedOnHoldId;
        if (restacks || Changes(db.Entry(hold)))
        {
            throw new HoldRevisionConflictException(hold.Id, expected, hold.Revision);
        }
    }

    /// <summary>True when the tracked hold's edited state differs from what was loaded.</summary>
    public static bool Changes(EntityEntry<Hold> entry)
    {
        entry.DetectChanges();
        return entry.Properties.Any(p => p.IsModified && Edited.Contains(p.Metadata.Name));
    }
}
