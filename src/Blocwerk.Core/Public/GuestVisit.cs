// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// What the server remembers of one visit to public walls: which made-up name each person has in it, and who was shown by
/// their real name. It lives as long as the page's connection and is never sent, written to disk or logged, so the next
/// visit and every other visitor get other names. In a gym's section one page's names wait in memory, for a short while,
/// for that page to go live (SectionNameHandoff).
/// </summary>
public sealed class GuestVisit
{
    private readonly Lock gate = new();
    private readonly Dictionary<Guid, string> names = [];
    private readonly HashSet<string> taken = new(StringComparer.Ordinal);
    private readonly HashSet<Guid> named = [];
    private readonly Func<int, int>? draw;

    /// <summary>Initializes a new instance of the <see cref="GuestVisit"/> class, which draws its names at random.</summary>
    public GuestVisit()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="GuestVisit"/> class with names a test can foresee.</summary>
    /// <param name="draw">Draws a number below the given one.</param>
    internal GuestVisit(Func<int, int> draw) => this.draw = draw;

    /// <summary>
    /// Settles how each person appears. Somebody this visit has seen by their real name is left out once they stop
    /// sharing: a made-up name taking the place of the real one would tell the visitor whose it is.
    /// </summary>
    /// <param name="people">The people around one wall.</param>
    /// <param name="part">The made-up names that are given around this wall.</param>
    /// <returns>The people as this visit shows them.</returns>
    public GuestCast Meet(IReadOnlyList<GuestPerson> people, GuestNamePart part)
    {
        lock (gate)
        {
            var real = KeysOf(people.SelectMany(p => p.Aliases.Prepend(p.Name)));
            real.UnionWith(part.Real);
            var shown = new Dictionary<Guid, GuestIdentity>();
            foreach (var person in people)
            {
                if (person.Showing == GuestShowing.AsThemselves && !string.IsNullOrWhiteSpace(person.Name))
                {
                    named.Add(person.Id);
                    shown[person.Id] = new GuestIdentity(person.Name.Trim(), MadeUp: false);
                }
                else if (person.Showing == GuestShowing.MadeUp && !named.Contains(person.Id) && NameOf(person.Id, real, part) is { } name)
                {
                    shown[person.Id] = new GuestIdentity(name, MadeUp: true);
                }
            }

            return new GuestCast(shown, people);
        }
    }

    /// <summary>
    /// Takes in the names of a page that was drawn for this visit: its made-up names count from now on. Whoever either of
    /// the two has seen by their real name stays seen, so <see cref="Meet"/> still leaves them out once they stop sharing.
    /// </summary>
    /// <param name="drawn">The visit the page was drawn with.</param>
    internal void Join(GuestVisit drawn)
    {
        lock (gate)
        {
            lock (drawn.gate)
            {
                foreach (var (id, name) in drawn.names)
                {
                    // Nobody else keeps a name the page shows for this person.
                    foreach (var other in names.Where(n => n.Key != id && n.Value == name).Select(n => n.Key).ToList())
                    {
                        names.Remove(other);
                    }

                    names[id] = name;
                }

                taken.UnionWith(drawn.taken);
                named.UnionWith(drawn.named);
            }
        }
    }

    /// <summary>The folded parts of real names, which no made-up name may touch.</summary>
    /// <param name="names">The names.</param>
    /// <returns>The parts.</returns>
    internal static HashSet<string> KeysOf(IEnumerable<string> names) =>
        names.Select(NameFolding.Visible).SelectMany(NameFolding.Words).SelectMany(w => NameFolding.Keys(w.Text)).ToHashSet();

    // A name once given stays, unless somebody with a part of it in their real name turned up since.
    private string? NameOf(Guid id, HashSet<string> real, GuestNamePart part)
    {
        if (names.TryGetValue(id, out var name) && !NameFolding.Words(name).Any(w => NameFolding.Keys(w.Text).Any(real.Contains)))
        {
            return name;
        }

        if (GuestNamePool.Pick(real, taken, part, draw) is not { } picked)
        {
            return null;
        }

        return names[id] = picked;
    }
}
