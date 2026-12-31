// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>The checks typed mounts, set names and prices pass before they are stored.</summary>
internal static class HoldProductChecks
{
    public const int MaxMembers = 100;
    public const int MemberNameMaxLength = 32;
    public const decimal MaxAmount = 100_000m;

    private static readonly HashSet<string> Currencies = ["EUR", "CHF", "GBP", "USD"];

    public static HoldMounts Mounts(HoldMounts mounts) =>
        (mounts & ~(HoldMounts.Screw | HoldMounts.Bolt)) == 0 ? mounts : throw new UserFacingException("Pick screws, a bolt or both.");

    /// <summary>
    /// The set as stored. A member keeps its id when it names one that <paramref name="known"/> has (a rename), or, without
    /// one, when a known member has exactly its name; every other one gets a new id. So no id ever moves to another hold.
    /// </summary>
    public static List<HoldSetMember>? Members(IReadOnlyList<HoldSetMember>? typed, IReadOnlyList<HoldSetMember> known)
    {
        if (typed is not { Count: > 0 })
        {
            return null;
        }

        if (typed.Count > MaxMembers)
        {
            throw new UserFacingException($"A set can have at most {MaxMembers} holds.");
        }

        var names = typed.Select(m => HoldProductNames.Checked(m.Name, MemberNameMaxLength, "hold")).ToList();
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
        {
            throw new UserFacingException("Every hold of the set needs its own name.");
        }

        // Ids the client names are taken first, so a name match can never take an id another row asked for.
        var named = typed.Select(m => m.Id).Where(id => known.Any(k => k.Id == id)).ToHashSet();
        var given = new HashSet<Guid>();
        var result = new List<HoldSetMember>(typed.Count);
        for (var i = 0; i < typed.Count; i++)
        {
            var id = named.Contains(typed[i].Id) && given.Add(typed[i].Id)
                ? typed[i].Id
                : known.FirstOrDefault(k => k.Name == names[i] && !named.Contains(k.Id) && given.Add(k.Id))?.Id ?? Guid.NewGuid();
            result.Add(new HoldSetMember(id, names[i]));
        }

        return result;
    }

    public static List<HoldPrice>? Prices(IReadOnlyList<HoldPrice>? typed)
    {
        if (typed is not { Count: > 0 })
        {
            return null;
        }

        if (typed.Any(p => !Enum.IsDefined(p.Region)) || typed.Select(p => p.Region).Distinct().Count() != typed.Count)
        {
            throw new UserFacingException("Give one price per region.");
        }

        var rounded = typed.Select(p => p with { Amount = Math.Round(p.Amount, 2) }).ToList();
        if (rounded.Any(p => p.Amount <= 0 || p.Amount > MaxAmount || !Currencies.Contains(p.Currency)))
        {
            throw new UserFacingException("A price needs an amount above zero in EUR, CHF, GBP or USD.");
        }

        return [.. rounded.OrderBy(p => p.Region)];
    }
}
