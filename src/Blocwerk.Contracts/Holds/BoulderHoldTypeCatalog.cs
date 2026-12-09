// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Helpers;

/// <summary>
/// The hold types of ONE wall: the built-in ones (<see cref="BoulderHoldTypes.Definitions"/>) followed by its own. Whatever
/// shows or reads a boulder's hold types by name asks the wall's catalog. A wall's own type is only ever set by a person,
/// never inferred from the holds.
/// </summary>
public sealed class BoulderHoldTypeCatalog
{
    private const string CustomIcon = "<circle cx=\"12\" cy=\"12\" r=\"8\"/><path d=\"M9 12h6M12 9v6\"/>";

    public BoulderHoldTypeCatalog(IEnumerable<WallHoldTypeDefinition>? own = null)
    {
        Own = (own ?? []).Where(t => BoulderHoldTypes.IsCustom(t.Flag)).OrderBy(t => (int)t.Flag).ToList();
        Definitions =
        [
            .. BoulderHoldTypes.Definitions,
            .. Own.Select(t => new BrowseDefinition<BoulderHoldType>(t.Flag, t.Name, CustomIcon)),
        ];
        Known = Definitions.Aggregate(BoulderHoldType.None, (acc, d) => acc | d.Value);
    }

    /// <summary>Gets the catalog of a wall without hold types of its own.</summary>
    public static BoulderHoldTypeCatalog BuiltIn { get; } = new();

    /// <summary>Gets the wall's own hold types, hidden ones included.</summary>
    public IReadOnlyList<WallHoldTypeDefinition> Own { get; }

    /// <summary>Gets every hold type of the wall in display order, hidden ones included.</summary>
    public IReadOnlyList<BrowseDefinition<BoulderHoldType>> Definitions { get; }

    /// <summary>Gets every type of the wall at once: what a form built from this catalog can show and switch off.</summary>
    public BoulderHoldType Known { get; }

    /// <summary>The types to offer: all but the hidden ones, plus any hidden one <paramref name="current"/> already has.</summary>
    /// <param name="current">The value being edited or shown.</param>
    /// <returns>The definitions, in display order.</returns>
    public IReadOnlyList<BrowseDefinition<BoulderHoldType>> Offered(BoulderHoldType current = BoulderHoldType.None) =>
        Definitions.Where(d => current.HasFlag(d.Value) || !Own.Any(t => t.Hidden && t.Flag == d.Value)).ToList();

    /// <summary>The types set in <paramref name="value"/> that this wall has, in display order.</summary>
    /// <param name="value">Any combination.</param>
    /// <returns>Their definitions.</returns>
    public IReadOnlyList<BrowseDefinition<BoulderHoldType>> Split(BoulderHoldType value) =>
        Definitions.Where(d => value.HasFlag(d.Value)).ToList();

    /// <summary>The definition of one type, or null when the wall has no such type.</summary>
    /// <param name="type">A single type.</param>
    /// <returns>The definition.</returns>
    public BrowseDefinition<BoulderHoldType>? Find(BoulderHoldType type) => Definitions.FirstOrDefault(d => d.Value == type);

    /// <summary>The names of the types in <paramref name="value"/>, as the boulders document and requests carry them.</summary>
    /// <param name="value">Any combination.</param>
    /// <returns>The names, in display order; empty for none.</returns>
    public IReadOnlyList<string> ToNames(BoulderHoldType value) => Split(value).Select(d => d.Label).ToList();

    /// <summary>
    /// The values a queued request sends for <paramref name="value"/>: a built-in type's name, a wall's own type's slug
    /// (<c>custom-16</c>), which still names it after a rename. <see cref="FromName"/> reads both.
    /// </summary>
    /// <param name="value">Any combination.</param>
    /// <returns>The values, in display order; empty for none.</returns>
    public IReadOnlyList<string> ToKeys(BoulderHoldType value) =>
        Split(value).Select(d => BoulderHoldTypes.IsCustom(d.Value) ? BoulderHoldTypes.Slug(d.Value) : d.Label).ToList();

    /// <summary>
    /// The type one name stands for: a built-in one by any of its spellings (<see cref="BoulderHoldTypes.FromSlug"/>), or one
    /// of the wall's own by its name, any case, or by its slug (<c>custom-16</c>) when the wall has it.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The type, or null for a name the wall does not know.</returns>
    public BoulderHoldType? FromName(string? name)
    {
        if (Own.FirstOrDefault(t => string.Equals(t.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase)) is { } own)
        {
            return own.Flag;
        }

        return BoulderHoldTypes.FromSlug(name) is { } type && Known.HasFlag(type) ? type : null;
    }

    /// <summary>The types a list of names stands for; a name the wall does not know is ignored.</summary>
    /// <param name="names">The names, or null.</param>
    /// <returns>The combination.</returns>
    public BoulderHoldType FromNames(IEnumerable<string?>? names) =>
        (names ?? []).Aggregate(BoulderHoldType.None, (acc, name) => acc | (FromName(name) ?? BoulderHoldType.None));

    /// <summary>How many families each type counts: a family counts once under each type a published member has.</summary>
    /// <param name="families">The hold types of each family.</param>
    /// <returns>The count per type, for every type in <see cref="Definitions"/>.</returns>
    public IReadOnlyDictionary<BoulderHoldType, int> CountBy(IEnumerable<BoulderHoldType> families)
    {
        var counts = Definitions.ToDictionary(d => d.Value, _ => 0);
        foreach (var value in families)
        {
            foreach (var definition in Definitions.Where(d => value.HasFlag(d.Value)))
            {
                counts[definition.Value]++;
            }
        }

        return counts;
    }
}
