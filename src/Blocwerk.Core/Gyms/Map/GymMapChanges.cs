// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>What differs between two maps, as the gym's people read it.</summary>
public static class GymMapChanges
{
    /// <summary>The longest summary.</summary>
    public const int SummaryMaxLength = 256;

    /// <summary>The differences; <paramref name="sectionNames"/> are the sections' names of now, for those a map gives none.</summary>
    public static IReadOnlyList<GymMapChange> Between(GymMapDocument? before, GymMapDocument after, IReadOnlyDictionary<Guid, string> sectionNames)
    {
        var old = before?.Floors ?? [];
        var changes = new List<GymMapChange>();
        Floors(changes, old, after.Floors);
        Sections(changes, old, after.Floors, sectionNames);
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
        List<GymMapChange> changes, IReadOnlyList<GymMapFloor> old, IReadOnlyList<GymMapFloor> now, IReadOnlyDictionary<Guid, string> names)
    {
        var before = Placed(old);
        var after = Placed(now);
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

        changes.AddRange(before.Values.Where(b => !after.ContainsKey(b.Section.Id))
            .Select(b => new GymMapChange(GymMapChangeKind.Removed, NameOf(b.Section), OffTheMap)));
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
        }
    }
}
