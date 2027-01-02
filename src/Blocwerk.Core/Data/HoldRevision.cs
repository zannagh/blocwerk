// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Blocwerk.Core.Data;

/// <summary>
/// Counts <see cref="Hold.Revision"/> up for every saved change to what the hold editors show. Measurements, fingerprints
/// and other background columns do not count, so a job refreshing them never makes an editor's copy stale. The revision
/// is the hold's concurrency token: a lost save is rebased and tried again (<see cref="ActivityRevision"/>), unless its
/// edit named the revision it was made on.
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
        nameof(Hold.MarkedChanged),
        nameof(Hold.IsVirtual),
        nameof(Hold.StackedOnHoldId),
        nameof(Hold.WallPanelId),
        nameof(Hold.PullDx),
        nameof(Hold.PullDy),
        nameof(Hold.SqueezeDx),
        nameof(Hold.SqueezeDy),
        nameof(Hold.TurnDeg),
        nameof(Hold.TurnFrameId),
        nameof(Hold.ForHand),
        nameof(Hold.UseWallArrow),
        nameof(Hold.HoldProductId),
        nameof(Hold.SetMemberId),
        nameof(Hold.Mount),
    ];

    /// <summary>The message of <see cref="HoldGoneException"/>.</summary>
    public const string HoldGone = "Hold not found";

    /// <summary>
    /// Saves the edit of <paramref name="holdId"/>. When the hold was deleted meanwhile, that is the <see cref="HoldGone"/>
    /// refusal, whether or not the edit named a revision; when the edit named the revision it was made on and lost to a
    /// newer one of that hold, a <see cref="HoldRevisionConflictException"/>. Any other conflict (a linked twin's, or a save
    /// that still lost after its retries) is rethrown as it is.
    /// </summary>
    public static async Task SaveEditAsync(BlocwerkDbContext db, Guid holdId, HoldEdit edit)
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException conflict) when (IsThisHolds(conflict, holdId))
        {
            var stored = await db.Holds.AsNoTracking().Where(h => h.Id == holdId).Select(h => (int?)h.Revision).FirstOrDefaultAsync();
            if (stored is null)
            {
                throw new HoldGoneException(holdId, conflict);
            }

            if (edit.ExpectedRevision is not { } expected || stored == expected)
            {
                throw;
            }

            throw new HoldRevisionConflictException(holdId, expected, stored.Value);
        }
    }

    /// <summary>Saves a mark or a delete of <paramref name="holdId"/>; a hold somebody deleted meanwhile is a <see cref="HoldGoneException"/>.</summary>
    public static async Task SaveUnlessGoneAsync(BlocwerkDbContext db, Guid holdId)
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException conflict) when (IsThisHolds(conflict, holdId))
        {
            if (await db.Holds.AsNoTracking().AnyAsync(h => h.Id == holdId))
            {
                throw;
            }

            throw new HoldGoneException(holdId, conflict);
        }
    }

    private static bool IsThisHolds(DbUpdateConcurrencyException conflict, Guid holdId) =>
        conflict.Entries.Any(e => e.Entity is Hold hold && hold.Id == holdId);

    /// <summary>True for a conflicting hold whose save may be rebased and tried again (its edit named no revision).</summary>
    public static bool Rebasable(EntityEntry entry) =>
        entry.Entity is Hold hold && !(entry.Context is BlocwerkDbContext db && db.HoldsEditedOnRevision.Contains(hold.Id));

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
        if (edit.ExpectedRevision is not { } expected)
        {
            return;
        }

        db.HoldsEditedOnRevision.Add(hold.Id);
        if (expected == hold.Revision)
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
