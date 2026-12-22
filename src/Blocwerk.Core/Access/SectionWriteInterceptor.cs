// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Access;

/// <summary>
/// The second lock on a gym section, behind the wall query filter: a person's save that touches one fails unless the
/// context was opened for that section and for writing (<see cref="GymClimberAccess"/>). It holds for a service that reads
/// past the filter too. Deleting what one wrote oneself always passes, for somebody barred too. Runs on every context, like <see cref="GuestWriteInterceptor"/>, and lets the same pass: work with
/// no user, and the flows that erase or merge an account or moderate. Bulk statements bypass it.
/// </summary>
public sealed class SectionWriteInterceptor : SaveChangesInterceptor
{
    /// <summary>The refusal of a save into a section that is not open for writing.</summary>
    public const string Refusal = "This gym section is not open for changes.";

    public static SectionWriteInterceptor Instance { get; } = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is BlocwerkDbContext db)
        {
            CheckAsync(db, CancellationToken.None).GetAwaiter().GetResult();
        }

        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is BlocwerkDbContext db)
        {
            await CheckAsync(db, cancellationToken);
        }

        return result;
    }

    private static async Task CheckAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        if ((db.ActingUser?.Id is null && db.CurrentUserId == Guid.Empty) || db.GuestWritesAllowed)
        {
            return;
        }

        var changed = db.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        var own = changed.Where(IsSection).Select(e => ((Wall)e.Entity).Id).ToHashSet();
        if (own.Any(id => !IsOpen(db, id, SectionAccess.Manage)))
        {
            throw new UnauthorizedAccessException(Refusal);
        }

        // A report is about a section and no content of it: whoever reads there may file one, also while barred. The feed's own
        // row is written along with whatever else is saved here, and decides nothing.
        // Walls that are tracked are known already; for the rest one question answers a whole save.
        var known = db.ChangeTracker.Entries<Wall>().Where(e => e.Entity.Kind == WallKind.Board).Select(e => e.Entity.Id).ToHashSet();
        var content = changed.Where(e => e.Entity is not (Wall or ContentReport or WallChange) && !IsOwnRemoval(db, e)).ToList();
        var walls = content.SelectMany(e => ValuesOf(e, WallReferences.WallId)).Where(id => !known.Contains(id)).Distinct().ToList();
        var boulders = content.Where(e => e.Metadata.FindProperty(WallReferences.WallId) is null)
            .SelectMany(e => ValuesOf(e, "BoulderId")).Distinct().ToList();
        if (walls.Count == 0 && boulders.Count == 0)
        {
            return;
        }

        var sections = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Kind == WallKind.Section
                && (walls.Contains(w.Id) || db.Boulders.Any(b => b.WallId == w.Id && boulders.Contains(b.Id))))
            .Select(w => w.Id).ToListAsync(ct);
        if (sections.Concat(own.Intersect(walls)).Any(id => !IsOpen(db, id, SectionAccess.TakePart)))
        {
            throw new UnauthorizedAccessException(Refusal);
        }
    }

    // By the stored kind too: a section turned into a wall is still a section's change.
    private static bool IsSection(EntityEntry entry) =>
        entry.Entity is Wall wall && (wall.Kind == WallKind.Section || (WallKind)entry.OriginalValues[nameof(Wall.Kind)]! == WallKind.Section);

    // By the stored author. On a kiosk tablet nobody takes anything back in a section.
    private static bool IsOwnRemoval(BlocwerkDbContext db, EntityEntry entry)
    {
        var author = entry.Metadata.FindProperty("UserId") ?? entry.Metadata.FindProperty(nameof(BetaVideo.UploadedByUserId));
        return entry.State == EntityState.Deleted && db.KioskWallId is null && author is not null
            && db.CurrentUserId != Guid.Empty && entry.OriginalValues[author] is Guid id && id == db.CurrentUserId;
    }

    private static bool IsOpen(BlocwerkDbContext db, Guid sectionId, SectionAccess needed) =>
        db.OpenSectionId == sectionId && db.OpenSectionAccess >= needed;

    // The value now and the one it had: a row moved out of a section is still that section's.
    private static IEnumerable<Guid> ValuesOf(EntityEntry entry, string property)
    {
        if (entry.Metadata.FindProperty(property) is null)
        {
            return [];
        }

        var tracked = entry.Property(property);
        return new[] { tracked.CurrentValue, tracked.OriginalValue }.OfType<Guid>();
    }
}
