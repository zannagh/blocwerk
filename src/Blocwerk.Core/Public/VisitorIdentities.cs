// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;

namespace Blocwerk.Core.Public;

/// <summary>
/// Who the people of a public wall are to one visit. Everything is a keyed hash under the visit's secret, bound to the
/// wall: nothing is stored, and another visit or another wall gives other names and handles. Each person's name comes from
/// that person's own hash (a prefix word and a pool name, several thousand combinations), so while the wall's people stay
/// the same, so do the names, and someone joining, leaving or changing their consent normally changes nobody else's. The
/// exception is a collision: when two people would get the same name, the one with the larger hash takes the next value
/// of their own hash. When the other one goes, that person takes the name back. The name they leave can be one that a
/// third person had to give up, who then takes it, and so on; when somebody comes, the same happens the other way round.
/// So a name can change inside a visit, but only along such a chain, and more than one person in it is very rare. A new
/// member whose real name is somebody's made-up one changes that one too. A name never equals a member's real one and
/// never carries a number. A person for whom no free name is found is left out of the visit altogether, sooner than shown
/// under a name that is taken. Only people who share their info have an avatar handle, and only if they have a picture.
/// </summary>
public static class VisitorIdentities
{
    private const int HandleBytes = 16;
    private const int MaxAttempts = 64;

    /// <summary>The identities of <paramref name="people"/> for the visit <paramref name="key"/>.</summary>
    /// <param name="key">The visit.</param>
    /// <param name="people">Every person of the wall.</param>
    /// <returns>Per user id, what the visit shows. The ids stay on the server.</returns>
    public static IReadOnlyDictionary<Guid, VisitorIdentity> Assign(VisitKey key, IEnumerable<VisitorPerson> people) =>
        Assign(key, people, PseudonymPool.Names, PseudonymPool.Prefixes);

    /// <summary><see cref="Assign(VisitKey, IEnumerable{VisitorPerson})"/> over a given pool (tests force a tiny one).</summary>
    /// <param name="key">The visit.</param>
    /// <param name="people">Every person of the wall.</param>
    /// <param name="names">The pool names.</param>
    /// <param name="prefixes">The prefix words.</param>
    /// <returns>Per user id, what the visit shows.</returns>
    internal static IReadOnlyDictionary<Guid, VisitorIdentity> Assign(
        VisitKey key, IEnumerable<VisitorPerson> people, IReadOnlyList<string> names, IReadOnlyList<string> prefixes)
    {
        var all = people.DistinctBy(p => p.Id).ToList();

        // No pseudonym may read as any member's real name, shared or not: it would point at that person.
        var real = new HashSet<string>(all.Select(p => p.Name.Trim()), StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<Guid, VisitorIdentity>();
        foreach (var person in all.Where(p => p.Shares))
        {
            result[person.Id] = new VisitorIdentity(person.Name, Hidden: false, person.HasAvatar ? HandleOf(key, person.Id) : null);
        }

        // Among people who would get the same name, the smallest hash keeps it and the others try their next one.
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var person in all.Where(p => !p.Shares).OrderBy(p => Order(key, p.Id)).ThenBy(p => p.Id))
        {
            if (FreeName(key, person.Id, names, prefixes, real, taken) is { } name)
            {
                result[person.Id] = new VisitorIdentity(name, Hidden: true, null);
            }
        }

        return result;
    }

    // The person's first name that is neither a member's real name nor taken, or null after MaxAttempts: then the person
    // is left out of the visit, sooner than shown under someone else's name.
    private static string? FreeName(
        VisitKey key, Guid userId, IReadOnlyList<string> names, IReadOnlyList<string> prefixes, HashSet<string> real, HashSet<string> taken)
    {
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var name = NameOf(key, userId, attempt, names, prefixes);
            if (!real.Contains(name) && taken.Add(name))
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>This visit's handle of a person's picture: a keyed hash under the visit's secret, bound to the wall.</summary>
    /// <param name="key">The visit.</param>
    /// <param name="userId">The person.</param>
    /// <returns>32 lowercase hex characters.</returns>
    public static string HandleOf(VisitKey key, Guid userId) => Convert.ToHexStringLower(key.Hash("avatar", userId).AsSpan(0, HandleBytes));

    private static ulong Order(VisitKey key, Guid userId) => BinaryPrimitives.ReadUInt64BigEndian(key.Hash("order", userId));

    // A prefix word in front of a pool name, both picked by the person's own hash; never the same word twice.
    private static string NameOf(VisitKey key, Guid userId, int attempt, IReadOnlyList<string> names, IReadOnlyList<string> prefixes)
    {
        var hash = key.Hash("name", userId, attempt);
        var name = names[(int)(BinaryPrimitives.ReadUInt64BigEndian(hash) % (ulong)names.Count)];
        var at = (int)(BinaryPrimitives.ReadUInt64BigEndian(hash.AsSpan(8)) % (ulong)prefixes.Count);
        var prefix = name.StartsWith(prefixes[at] + " ", StringComparison.Ordinal) ? prefixes[(at + 1) % prefixes.Count] : prefixes[at];
        return $"{prefix} {name}";
    }
}
