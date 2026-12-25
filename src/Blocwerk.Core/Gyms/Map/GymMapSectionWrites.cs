// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>Creates and renames the sections a map says so about, in the caller's transaction.</summary>
internal static class GymMapSectionWrites
{
    /// <summary>The map with the sections as they are stored: a new one gets its id here, never from the browser.</summary>
    public static async Task<GymMapDocument> ApplyAsync(
        BlocwerkDbContext db, Guid gymId, GymMapDocument map, GymMapGymSections sections, User user, CancellationToken ct)
    {
        var all = map.Floors.SelectMany(f => f.Sections).ToList();
        var added = all.Where(s => !sections.IsOpen(s.Id)).ToList();
        var renamed = all.Where(s => sections.IsOpen(s.Id) && s.Name is not null && s.Name != sections.NameOf(s.Id)).ToList();
        await EnsureUsableAsync(db, added, ct);
        EnsureTargetsOpen(map, sections, added);
        EnsureNamesFree(sections, map, added, renamed);

        // One at a time: a context has one section open, and each save is checked against it.
        foreach (var entry in renamed)
        {
            await RenameAsync(db, entry, user, ct);
        }

        var ids = added.ToDictionary(s => s.Id, _ => Guid.NewGuid());
        foreach (var entry in added)
        {
            var section = await GymSectionAdding.PrepareAsync(db, gymId, ids[entry.Id], entry.Name!, user.Id, ct);
            GymSectionAdding.Add(db, section, user);
            await db.SaveChangesAsync(ct);
        }

        var stored = GymMapGymSections.Map(map, _ => true, s => s with { Id = ids.GetValueOrDefault(s.Id, s.Id) });
        return stored with
        {
            Removed = map.Removed?.Select(r => r with { MoveTo = r.MoveTo is { } to ? ids.GetValueOrDefault(to, to) : null }).ToList(),
        };
    }

    // Boulders go to a section that is open now, or to one this publish adds.
    private static void EnsureTargetsOpen(GymMapDocument map, GymMapGymSections sections, List<GymMapSection> added)
    {
        if ((map.Removed ?? []).Any(r => r.MoveTo is { } to && !sections.IsOpen(to) && added.All(a => a.Id != to)))
        {
            throw new UserFacingException(GymMapService.ClosedTargetMessage);
        }
    }

    // An id that is no open section of this gym has to be nobody's, and a new section needs a name.
    private static async Task EnsureUsableAsync(BlocwerkDbContext db, List<GymMapSection> added, CancellationToken ct)
    {
        var ids = added.Select(s => s.Id).ToList();
        if (await db.Walls.IgnoreQueryFilters().AnyAsync(w => ids.Contains(w.Id), ct))
        {
            throw new UserFacingException(GymMapService.SectionMessage);
        }

        if (added.Any(s => s.Name is null))
        {
            throw new UserFacingException(GymSectionService.NameMessage);
        }
    }

    // Against the names as they will be afterwards, so two sections can swap theirs.
    private static void EnsureNamesFree(
        GymMapGymSections sections, GymMapDocument map, List<GymMapSection> added, List<GymMapSection> renamed)
    {
        // A section that is removed gives its name free.
        var removed = (map.Removed ?? []).Select(r => r.SectionId).ToHashSet();
        var after = sections.Names.Where(n => sections.IsOpen(n.Key) && !removed.Contains(n.Key)).ToDictionary(n => n.Key, n => n.Value);
        var changed = added.Concat(renamed).ToList();
        foreach (var entry in changed)
        {
            after[entry.Id] = entry.Name!;
        }

        if (changed.Any(c => after.Any(a => a.Key != c.Id && string.Equals(a.Value, c.Name, StringComparison.OrdinalIgnoreCase))))
        {
            throw new UserFacingException(GymSectionService.SameNameMessage);
        }
    }

    private static async Task RenameAsync(BlocwerkDbContext db, GymMapSection entry, User user, CancellationToken ct)
    {
        if (!await GymClimberAccess.OpenAsync(db, entry.Id, user.Id, SectionAccess.Manage, ct))
        {
            throw new UnauthorizedAccessException(GymMapService.NotAllowed);
        }

        var section = await db.Walls.SingleAsync(w => w.Id == entry.Id, ct);
        section.Name = entry.Name!;
        GymSectionService.Log(db, section, user, GymLogType.SectionRenamed);
        await db.SaveChangesAsync(ct);
    }
}
