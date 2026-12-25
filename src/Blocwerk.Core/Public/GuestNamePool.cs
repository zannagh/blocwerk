// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;

namespace Blocwerk.Core.Public;

/// <summary>
/// The invented climber names a guest of a public wall reads instead of a person's: an everyday first name and a surname
/// nobody has. Picked at random for a visit, so a name says nothing about the person behind it.
/// </summary>
public static class GuestNamePool
{
    /// <summary>Gets the first names.</summary>
    public static IReadOnlyList<string> First { get; } =
    [
        "Alma", "Arvid", "Bela", "Birte", "Carlo", "Cleo", "Dario", "Edda", "Elio", "Enno", "Fanny", "Finja", "Gesa", "Gil", "Hedda",
        "Henk", "Ida", "Ilja", "Imke", "Jella", "Joris", "Juno", "Kasimir", "Keno", "Lasse", "Levke", "Linus", "Lotte", "Malou", "Mika",
        "Mirte", "Nele", "Nilo", "Oda", "Okke", "Oona", "Pelle", "Pia", "Quirin", "Rasmus", "Ronja", "Runa", "Sanna", "Selma", "Silas",
        "Smilla", "Stine", "Svea", "Tilda", "Tjark", "Tove", "Ulla", "Veit", "Vito", "Wanda", "Wim", "Yara", "Yorick", "Zita", "Zoe",
    ];

    /// <summary>Gets the surnames, each made of climbing words.</summary>
    public static IReadOnlyList<string> Last { get; } =
    [
        "Bergzeh", "Chalkmann", "Chalkwood", "Crimpfield", "Crimpley", "Dachkante", "Dynostein", "Fingerloch", "Flashberg", "Footswap",
        "Greifenfels", "Griffith-Jug", "Hakenfuss", "Heelhook", "Henkelmann", "Highstep", "Jugendrun", "Jughandle", "Kantenreiter",
        "Kletterbein", "Kneebar", "Leistenfeld", "Lochgriff", "Magnesia", "Mantelmann", "Moonkick", "Nohandrest", "Overhangen",
        "Pinchbeck", "Pinchwell", "Plattenberg", "Pocketwell", "Pumpington", "Querzug", "Reibungsmann", "Rockover", "Schuhgummi",
        "Sidepull", "Sitstart", "Sloperson", "Slopewood", "Smearing", "Spotterby", "Tapefinger", "Topoutsen", "Topstein", "Toehook",
        "Trittfest", "Undercling", "Volumen", "Wandlaeufer", "Zangengriff",
    ];

    /// <summary>A random name whose parts are no part of a real name, and that nobody else has.</summary>
    /// <param name="real">The folded parts of every real name around the wall (<see cref="NameFolding"/>).</param>
    /// <param name="taken">The names already given in this visit; the pick is added.</param>
    /// <param name="part">The names that are given around this wall.</param>
    /// <param name="draw">Draws a number below the given one; a test hands in its own.</param>
    /// <returns>The name, or null when none is free: the person is then left out, sooner than shown under a taken name.</returns>
    public static string? Pick(IReadOnlySet<string> real, ISet<string> taken, GuestNamePart part, Func<int, int>? draw = null)
    {
        var first = part.First.Where(n => !Touches(n, real)).ToList();
        var last = part.Last.Where(n => !Touches(n, real)).ToList();
        var free = first.SelectMany(f => last.Select(l => $"{f} {l}")).Where(n => !taken.Contains(n)).ToList();
        if (free.Count == 0)
        {
            return null;
        }

        // Another first name than everybody so far while there is one, so that two people are easy to tell apart.
        var used = taken.Select(n => n.Split(' ')[0]).ToHashSet(StringComparer.Ordinal);
        var fresh = free.Where(n => !used.Contains(n.Split(' ')[0])).ToList();
        var from = fresh.Count > 0 ? fresh : free;
        var name = from[(draw ?? RandomNumberGenerator.GetInt32)(from.Count)];
        taken.Add(name);
        return name;
    }

    private static bool Touches(string name, IReadOnlySet<string> real) =>
        NameFolding.Words(name).Any(w => NameFolding.Keys(w.Text).Any(real.Contains));
}
