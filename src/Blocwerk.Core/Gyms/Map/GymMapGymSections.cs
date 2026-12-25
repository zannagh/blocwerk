// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>A map against the gym's sections as they are now. A closed or deleted section is on no map that is read.</summary>
internal sealed class GymMapGymSections
{
    private readonly Dictionary<Guid, (string Name, bool Open)> sections;

    private GymMapGymSections(Dictionary<Guid, (string Name, bool Open)> sections) => this.sections = sections;

    public IReadOnlyDictionary<Guid, string> Names => sections.ToDictionary(s => s.Key, s => s.Value.Name);

    public static async Task<GymMapGymSections> LoadAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        var rows = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.GymId == gymId && w.Kind == WallKind.Section)
            .Select(w => new { w.Id, w.Name, w.IsActive })
            .ToListAsync(ct);
        return new GymMapGymSections(rows.ToDictionary(r => r.Id, r => (r.Name, r.IsActive)));
    }

    public bool IsOpen(Guid id) => sections.TryGetValue(id, out var s) && s.Open;

    public bool IsClosed(Guid id) => sections.TryGetValue(id, out var s) && !s.Open;

    public string? NameOf(Guid id) => sections.TryGetValue(id, out var s) ? s.Name : null;

    /// <summary>For readers of a published map: open sections only, under their names of now.</summary>
    public GymMapDocument AsRead(GymMapDocument map) =>
        Map(map, s => IsOpen(s.Id), s => s with { Name = NameOf(s.Id) }) with { Removed = null };

    /// <summary>For somebody who looks at an earlier version, or goes back to it.</summary>
    public GymMapOldVersion AsVersion(GymMapDocument map)
    {
        var gone = map.Floors.SelectMany(f => f.Sections).Where(s => !IsOpen(s.Id)).Select(s => NameOf(s.Id) ?? "A section");
        return new(AsRead(map), Map(map, _ => true, s => s with { Name = NameOf(s.Id) }) with { Removed = null }, [.. gone.Distinct()]);
    }

    /// <summary>For the draft: a new section stays, and a name stays only where it differs from the one of now.</summary>
    public GymMapDocument AsDraft(GymMapDocument map) => Keeping(
        Map(map, s => IsOpen(s.Id) || (s.Name is not null && !IsClosed(s.Id)), s => s.Name == NameOf(s.Id) ? s with { Name = null } : s),
        r => IsOpen(r.SectionId));

    /// <summary>The map with only those of its removals.</summary>
    public static GymMapDocument Keeping(GymMapDocument map, Func<GymMapRemoval, bool> keep) =>
        map with { Removed = map.Removed?.Where(keep).ToList() is { Count: > 0 } kept ? kept : null };

    /// <summary>Refuses a removal of anything but a section of this gym, and boulders going to anything but one or one on the map.</summary>
    public void EnsureRemovalsKnown(GymMapDocument map)
    {
        var drawn = map.Floors.SelectMany(f => f.Sections).Select(s => s.Id).ToHashSet();
        if ((map.Removed ?? []).Any(r => !sections.ContainsKey(r.SectionId)
            || (r.MoveTo is { } to && !sections.ContainsKey(to) && !drawn.Contains(to))))
        {
            throw new UserFacingException(GymMapService.SectionMessage);
        }
    }

    public static GymMapDocument Map(GymMapDocument map, Func<GymMapSection, bool> keep, Func<GymMapSection, GymMapSection> change) =>
        map with { Floors = [.. map.Floors.Select(f => f with { Sections = [.. f.Sections.Where(keep).Select(change)] })] };
}
