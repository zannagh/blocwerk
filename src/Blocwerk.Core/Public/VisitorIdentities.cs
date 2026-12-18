// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;

namespace Blocwerk.Core.Public;

/// <summary>
/// Who the people of a public wall are to one visit. Everything is derived from the visit's key with a keyed hash, so
/// nothing is stored, the same person keeps one name for the whole visit, and the next visit gets other names. Assign
/// over all the people of the wall at once, not over the ones in one answer: that is what keeps two people from ever
/// sharing a name and a person's name from depending on who else an answer mentions.
/// </summary>
public static class VisitorIdentities
{
    private const int HandleBytes = 16;

    /// <summary>The identities of <paramref name="people"/> for the visit <paramref name="key"/>.</summary>
    /// <param name="key">The visit's key.</param>
    /// <param name="people">Every person of the wall.</param>
    /// <returns>Per user id, what the visit shows. The ids stay on the server.</returns>
    public static IReadOnlyDictionary<Guid, VisitorIdentity> Assign(VisitKey key, IEnumerable<VisitorPerson> people)
    {
        var all = people.DistinctBy(p => p.Id).ToList();
        var taken = new HashSet<string>(all.Where(p => p.Shares).Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<Guid, VisitorIdentity>();
        foreach (var person in all.Where(p => p.Shares))
        {
            result[person.Id] = new VisitorIdentity(person.Name, Hidden: false, Handle(key, person));
        }

        // In the order of their hashes, so the outcome does not depend on the order the people were listed in.
        foreach (var person in all.Where(p => !p.Shares).OrderBy(p => Index(key, p.Id)).ThenBy(p => p.Id))
        {
            result[person.Id] = new VisitorIdentity(FreeName(Index(key, person.Id), taken), Hidden: true, Handle(key, person));
        }

        return result;
    }

    /// <summary>This visit's handle of a person's picture: a keyed hash, which does not lead back to the user id.</summary>
    /// <param name="key">The visit's key.</param>
    /// <param name="userId">The person.</param>
    /// <returns>32 lowercase hex characters.</returns>
    public static string HandleOf(VisitKey key, Guid userId) => Convert.ToHexStringLower(key.Hash("avatar", userId).AsSpan(0, HandleBytes));

    private static string? Handle(VisitKey key, VisitorPerson person) => person.HasAvatar ? HandleOf(key, person.Id) : null;

    private static ulong Index(VisitKey key, Guid userId) => BinaryPrimitives.ReadUInt64BigEndian(key.Hash("name", userId));

    // The pool name at the hash, or the next free one; once the pool is used up, names get a number.
    private static string FreeName(ulong index, HashSet<string> taken)
    {
        var pool = PseudonymPool.Names;
        for (var round = 0; ; round++)
        {
            for (var step = 0; step < pool.Count; step++)
            {
                var name = pool[(int)((index + (ulong)step) % (ulong)pool.Count)];
                var candidate = round == 0 ? name : $"{name} {round + 1}";
                if (taken.Add(candidate))
                {
                    return candidate;
                }
            }
        }
    }
}
