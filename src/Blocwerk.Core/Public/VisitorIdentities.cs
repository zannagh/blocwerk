// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;

namespace Blocwerk.Core.Public;

/// <summary>
/// Who the people of a public wall are to one visit. Everything is a keyed hash under the visit's secret, bound to the
/// wall: nothing is stored, the same person keeps one name for the whole visit, and another visit or another wall gives
/// other names and handles. Each person's name depends on that person alone (a prefix word and a pool name, several
/// thousand combinations), so someone joining, leaving or changing their consent moves nobody else's name. Only when two
/// people would get the same name, or a name equals a member's real one, does the later of them take the next value of
/// their own hash; no name carries a number.
/// </summary>
public static class VisitorIdentities
{
    private const int HandleBytes = 16;
    private const int MaxAttempts = 64;

    /// <summary>The identities of <paramref name="people"/> for the visit <paramref name="key"/>.</summary>
    /// <param name="key">The visit.</param>
    /// <param name="people">Every person of the wall.</param>
    /// <returns>Per user id, what the visit shows. The ids stay on the server.</returns>
    public static IReadOnlyDictionary<Guid, VisitorIdentity> Assign(VisitKey key, IEnumerable<VisitorPerson> people)
    {
        var all = people.DistinctBy(p => p.Id).ToList();

        // No pseudonym may read as any member's real name, shared or not: it would point at that person.
        var real = new HashSet<string>(all.Select(p => p.Name.Trim()), StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<Guid, VisitorIdentity>();
        foreach (var person in all.Where(p => p.Shares))
        {
            result[person.Id] = new VisitorIdentity(person.Name, Hidden: false, person.HasAvatar ? HandleOf(key, person.Id) : null);
        }

        var first = all.Where(p => !p.Shares).ToDictionary(p => p.Id, p => NameOf(key, p.Id, 0));
        var taken = new HashSet<string>(StringComparer.Ordinal);

        // Whoever holds a first name alone keeps it; among people with the same one, the smallest hash keeps it.
        foreach (var person in all.Where(p => !p.Shares).OrderBy(p => Order(key, p.Id)).ThenBy(p => p.Id))
        {
            var name = first[person.Id];
            for (var attempt = 1; (real.Contains(name) || !taken.Add(name)) && attempt < MaxAttempts; attempt++)
            {
                name = NameOf(key, person.Id, attempt);
            }

            result[person.Id] = new VisitorIdentity(name, Hidden: true, person.HasAvatar ? HandleOf(key, person.Id) : null);
        }

        return result;
    }

    /// <summary>This visit's handle of a person's picture: a keyed hash under the visit's secret, bound to the wall.</summary>
    /// <param name="key">The visit.</param>
    /// <param name="userId">The person.</param>
    /// <returns>32 lowercase hex characters.</returns>
    public static string HandleOf(VisitKey key, Guid userId) => Convert.ToHexStringLower(key.Hash("avatar", userId).AsSpan(0, HandleBytes));

    private static ulong Order(VisitKey key, Guid userId) => BinaryPrimitives.ReadUInt64BigEndian(key.Hash("order", userId));

    // A prefix word in front of a pool name, both picked by the person's own hash; never the same word twice.
    private static string NameOf(VisitKey key, Guid userId, int attempt)
    {
        var hash = key.Hash("name", userId, attempt);
        var names = PseudonymPool.Names;
        var prefixes = PseudonymPool.Prefixes;
        var name = names[(int)(BinaryPrimitives.ReadUInt64BigEndian(hash) % (ulong)names.Count)];
        var at = (int)(BinaryPrimitives.ReadUInt64BigEndian(hash.AsSpan(8)) % (ulong)prefixes.Count);
        var prefix = name.StartsWith(prefixes[at] + " ", StringComparison.Ordinal) ? prefixes[(at + 1) % prefixes.Count] : prefixes[at];
        return $"{prefix} {name}";
    }
}
