// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>What differs between two maps, as the gym's people read it.</summary>
public static class GymMapChanges
{
    /// <summary>The longest summary.</summary>
    public const int SummaryMaxLength = 256;

    /// <summary>
    /// The differences; <paramref name="sectionNames"/> are the sections' names of now, for those a map gives none, and
    /// <paramref name="standing"/> counts the boulders of the sections <paramref name="after"/> removes.
    /// </summary>
    public static IReadOnlyList<GymMapChange> Between(
        GymMapDocument? before,
        GymMapDocument after,
        IReadOnlyDictionary<Guid, string> sectionNames,
        IReadOnlyDictionary<Guid, int>? standing = null)
    {
        var old = before?.Floors ?? [];
        var changes = new List<GymMapChange>();
        Floors(changes, old, after.Floors);
        Sections(changes, old, after, sectionNames);
        Removals(changes, after, sectionNames, standing);
        Drawings(changes, old, after.Floors);
        var ids = old.Select(f => f.Id).ToList();
        var now = after.Floors.Select(f => f.Id).ToList();
        if (!ids.SequenceEqual(now) && ids.ToHashSet().SetEquals(now))
        {
            changes.Add(new(GymMapChangeKind.Moved, "Order of the floors", null));
        }

        return changes;
    }

    /// <summary>The first three things, and how many more.</summary>
    public static string Summary(IReadOnlyList<GymMapChange> changes)
    {
        var text = string.Join(", ", changes.Take(3).Select(c => c.What));
        text += changes.Count > 3 ? $" and {changes.Count - 3} more" : string.Empty;
        return text.Length <= SummaryMaxLength ? text : text[..SummaryMaxLength];
    }

    private static void Floors(List<GymMapChange> changes, IReadOnlyList<GymMapFloor> old, IReadOnlyList<GymMapFloor> now)
    {
        foreach (var floor in now)
        {
            var was = old.FirstOrDefault(f => f.Id == floor.Id);
            if (was is null)
            {
                changes.Add(new(GymMapChangeKind.Added, $"Floor “{floor.Name}”", null));
            }
            else if (was.Name != floor.Name)
            {
                changes.Add(new(GymMapChangeKind.Renamed, $"Floor “{was.Name}”", $"is now “{floor.Name}”"));
            }
        }

        changes.AddRange(old.Where(f => now.All(n => n.Id != f.Id)).Select(f => new GymMapChange(GymMapChangeKind.Removed, $"Floor “{f.Name}”", null)));
    }

    private static void Sections(
        List<GymMapChange> changes, IReadOnlyList<GymMapFloor> old, GymMapDocument now, IReadOnlyDictionary<Guid, string> names)
    {
        var before = Placed(old);
        var after = Placed(now.Floors);
        var removed = (now.Removed ?? []).Select(r => r.SectionId).ToHashSet();
        string NameOf(GymMapSection s) => s.Name ?? names.GetValueOrDefault(s.Id) ?? "A section";
        foreach (var (section, floor) in after.Values)
        {
            if (!before.TryGetValue(section.Id, out var was))
            {
                changes.Add(new(GymMapChangeKind.Added, NameOf(section), floor.Name));
                continue;
            }

            if (NameOf(was.Section) != NameOf(section))
            {
                changes.Add(new(GymMapChangeKind.Renamed, NameOf(was.Section), $"is now “{NameOf(section)}”"));
            }

            if (Placement(was.Section, was.Floor, section, floor) is { } placement)
            {
                changes.Add(new(placement.Kind, NameOf(section), placement.More));
            }
        }

        changes.AddRange(before.Values.Where(b => !after.ContainsKey(b.Section.Id) && !removed.Contains(b.Section.Id))
            .Select(b => new GymMapChange(GymMapChangeKind.Removed, NameOf(b.Section), OffTheMap)));
    }

    private static void Removals(
        List<GymMapChange> changes, GymMapDocument after, IReadOnlyDictionary<Guid, string> names, IReadOnlyDictionary<Guid, int>? standing)
    {
        var drawn = Placed(after.Floors);
        string NameOf(Guid id) =>
            (drawn.TryGetValue(id, out var d) ? d.Section.Name : null) ?? names.GetValueOrDefault(id) ?? "A section";
        foreach (var removal in after.Removed ?? [])
        {
            var count = standing?.GetValueOrDefault(removal.SectionId) ?? 0;
            var boulders = count == 1 ? "1 boulder goes" : $"{count} boulders go";
            var where = removal.MoveTo is { } to ? $"“{NameOf(to)}”" : "the archive";
            var more = count == 0 ? "is closed" : $"{boulders} to {where}";
            changes.Add(new(GymMapChangeKind.Removed, NameOf(removal.SectionId), more));
        }
    }

    private const string OffTheMap = "only off the map, its boulders stay";

    private static (GymMapChangeKind Kind, string More)? Placement(GymMapSection was, GymMapFloor oldFloor, GymMapSection section, GymMapFloor floor)
    {
        if (was.Points is null && section.Points is not null)
        {
            return (GymMapChangeKind.Added, "is on the map now");
        }

        if (was.Points is not null && section.Points is null)
        {
            return (GymMapChangeKind.Removed, OffTheMap);
        }

        if (!GymMapJson.Same(was.Points, section.Points))
        {
            return (GymMapChangeKind.Moved, "has another shape or place");
        }

        return oldFloor.Id == floor.Id ? null : (GymMapChangeKind.Moved, "is on another floor");
    }

    private static Dictionary<Guid, (GymMapSection Section, GymMapFloor Floor)> Placed(IReadOnlyList<GymMapFloor> floors) =>
        floors.SelectMany(f => f.Sections.Select(s => (Section: s, Floor: f))).ToDictionary(p => p.Section.Id);

    private static void Drawings(List<GymMapChange> changes, IReadOnlyList<GymMapFloor> old, IReadOnlyList<GymMapFloor> now)
    {
        foreach (var floor in now)
        {
            if (old.FirstOrDefault(f => f.Id == floor.Id) is not { } was)
            {
                continue;
            }

            void Moved(bool same, string what)
            {
                if (!same)
                {
                    changes.Add(new(GymMapChangeKind.Moved, what, floor.Name));
                }
            }

            Moved(was.Width == floor.Width && was.Height == floor.Height, "Size");
            Moved(GymMapJson.Same(was.Outline, floor.Outline), "Outline");
            Moved(GymMapJson.Same(was.Walls, floor.Walls), "Wall lines");
            Moved(GymMapJson.Same(was.Labels, floor.Labels), "Labels");
            Moved(GymMapJson.Same(was.Climbing ?? [], floor.Climbing ?? []), "Climbing walls");
            Moved(GymMapJson.Same(was.Mats ?? [], floor.Mats ?? []), "Mats");
            Moved(GymMapJson.Same(was.Stairs ?? [], floor.Stairs ?? []), "Stairs");
        }
    }
}
