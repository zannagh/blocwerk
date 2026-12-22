// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>The sections of a gym, for whoever opens its page.</summary>
public sealed partial class SectionBoulderService
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<GymSectionCard>> SectionsAsync(Guid gymId, CancellationToken ct = default)
    {
        // Asked by a page that shows more than sections: whoever may not read them gets none, and still the page.
        if (kiosk?.IsKiosk == true || await ReaderAsync() is not { } reader)
        {
            return [];
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = reader;
        if (!await GymClimberAccess.MayReadAsync(db, gymId, reader, ct))
        {
            return [];
        }

        var runs = await GymClimberAccess.RunsGymAsync(db, gymId, reader, ct);
        var sections = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.GymId == gymId && w.Kind == WallKind.Section && w.IsActive)
            .OrderBy(w => w.Name).ThenBy(w => w.Id)
            .Select(w => new { w.Id, w.Name })
            .ToListAsync(ct);
        var ids = sections.Select(s => s.Id).ToArray();

        // Counts and days only, nobody's name: the same boulders as ReadAsync lists for this reader.
        var boulders = (await db.Boulders.IgnoreQueryFilters().AsNoTracking()
            .Where(b => ids.Contains(b.WallId) && !b.IsArchived && !b.IsDraft && (b.TakenDown == null || runs || b.CreatedByUserId == reader))
            .Select(b => new { b.WallId, b.SetOn, b.CreatedAt, b.HoldColor })
            .ToListAsync(ct)).ToLookup(b => b.WallId);
        return sections.ConvertAll(s => new GymSectionCard(
            s.Id,
            s.Name,
            boulders[s.Id].Count(),
            boulders[s.Id].Select(b => (DateOnly?)SetDay(b.SetOn, b.CreatedAt)).Max(),
            SectionColors.Keys.Where(key => boulders[s.Id].Any(b => b.HoldColor == key)).ToList()));
    }

    // Null for nobody signed in and for a suspended account.
    private async Task<Guid?> ReaderAsync()
    {
        try
        {
            return (await currentUser.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static DateOnly SetDay(DateOnly? setOn, DateTimeOffset createdAt) => setOn ?? DateOnly.FromDateTime(createdAt.UtcDateTime);
}
