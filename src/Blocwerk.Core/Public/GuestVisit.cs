// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// What the server remembers of one visit to public walls: which made-up name each person has in it, and who was shown by
/// their real name. It lives as long as the page's connection and is never sent, stored or logged, so the next visit and
/// every other visitor get other names.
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
    /// <returns>The people as this visit shows them.</returns>
    public GuestCast Meet(IReadOnlyList<GuestPerson> people)
    {
        lock (gate)
        {
            var real = people.SelectMany(p => p.Aliases.Prepend(p.Name)).Select(NameFolding.Visible).SelectMany(NameFolding.Words).SelectMany(w => NameFolding.Keys(w.Text)).ToHashSet();
            var shown = new Dictionary<Guid, GuestIdentity>();
            foreach (var person in people)
            {
                if (person.Showing == GuestShowing.AsThemselves && !string.IsNullOrWhiteSpace(person.Name))
                {
                    named.Add(person.Id);
                    shown[person.Id] = new GuestIdentity(person.Name.Trim(), MadeUp: false);
                }
                else if (person.Showing == GuestShowing.MadeUp && !named.Contains(person.Id) && NameOf(person.Id, real) is { } name)
                {
                    shown[person.Id] = new GuestIdentity(name, MadeUp: true);
                }
            }

            return new GuestCast(shown, people);
        }
    }

    // A name once given stays, unless somebody with a part of it in their real name turned up since.
    private string? NameOf(Guid id, HashSet<string> real)
    {
        if (names.TryGetValue(id, out var name) && !NameFolding.Words(name).Any(w => NameFolding.Keys(w.Text).Any(real.Contains)))
        {
            return name;
        }

        if (GuestNamePool.Pick(real, taken, draw) is not { } picked)
        {
            return null;
        }

        return names[id] = picked;
    }
}
