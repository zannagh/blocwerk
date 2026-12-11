// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The made-up climbers of one demo copy: each person of the source wall becomes one new account with a random name
/// such as "Mara K.", the same one every time they come up within the copy. The name is drawn at random, never from the
/// person, and never shares a first name with anybody on the source wall. The Ghost stays the Ghost, and a hidden
/// account becomes the Ghost too, as it is credited to nobody on its own wall.
/// </summary>
/// <param name="realNames">The source wall's people's names; no pseudonym starts with one of their first names.</param>
/// <param name="isHidden">Whether a user is a hidden account.</param>
internal sealed class DemoPseudonyms(IEnumerable<string> realNames, Func<Guid, bool> isHidden)
{
    private const string Initials = "ABDEFGHKLMNPRSTVWZ";

    private static readonly string[] FirstNames =
    [
        "Mara", "Jonas", "Lea", "Tomas", "Ines", "Kai", "Nora", "Felix", "Yara", "Linus", "Elif", "Mats", "Ada", "Ruben",
        "Selma", "Noah", "Ivy", "Emil", "Lina", "Oskar", "Zoe", "Bastian", "Mila", "Jari", "Ronja", "Levi", "Alva", "Nils",
        "Juna", "Milan", "Frida", "Elias", "Tessa", "Arne", "Kira", "Malte", "Ylva", "Timo", "Nele", "Lasse",
    ];

    private readonly Dictionary<Guid, Guid> byPerson = [];
    private readonly List<User> created = [];
    private readonly Queue<string> names = Pool(realNames);

    /// <summary>The accounts made so far, to be added to the database.</summary>
    public IReadOnlyList<User> Created => created;

    /// <summary>The account that stands in for <paramref name="personId"/> on the demo wall.</summary>
    /// <param name="personId">A user of the source wall.</param>
    /// <returns>The pseudonym's id.</returns>
    public Guid For(Guid personId)
    {
        if (GhostUser.Is(personId) || isHidden(personId))
        {
            return GhostUser.Id;
        }

        if (!byPerson.TryGetValue(personId, out var id))
        {
            var user = DemoUsers.Create(names.TryDequeue(out var name) ? name : $"Climber {created.Count + 1}");
            created.Add(user);
            byPerson[personId] = id = user.Id;
        }

        return id;
    }

    private static Queue<string> Pool(IEnumerable<string> realNames)
    {
        var taken = realNames.Select(FirstWord).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pool = FirstNames.Where(n => !taken.Contains(n))
            .SelectMany(n => Initials.Select(i => $"{n} {i}."))
            .ToArray();
        RandomNumberGenerator.Shuffle(pool.AsSpan());
        return new Queue<string>(pool);
    }

    private static string FirstWord(string name) =>
        name.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
}
