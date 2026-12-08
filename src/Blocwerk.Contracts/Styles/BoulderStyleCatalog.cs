// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Helpers;

/// <summary>
/// The styles of ONE wall: the built-in ones (<see cref="BoulderStyles.Definitions"/>) followed by its own. Whatever shows
/// or reads a boulder's styles by name asks the wall's catalog.
/// </summary>
public sealed class BoulderStyleCatalog
{
    private const string CustomIcon = "<path d=\"M3 12V3h9l9 9-9 9z\"/><circle cx=\"8\" cy=\"8\" r=\"1.5\"/>";

    public BoulderStyleCatalog(IEnumerable<WallStyleDefinition>? own = null)
    {
        Own = (own ?? []).Where(s => BoulderStyles.IsCustom(s.Flag)).OrderBy(s => (int)s.Flag).ToList();
        Definitions =
        [
            .. BoulderStyles.Definitions,
            .. Own.Select(s => new BrowseDefinition<BoulderStyle>(s.Flag, s.Name, CustomIcon)),
        ];
    }

    /// <summary>Gets the catalog of a wall without styles of its own.</summary>
    public static BoulderStyleCatalog BuiltIn { get; } = new();

    /// <summary>Gets the wall's own styles, hidden ones included.</summary>
    public IReadOnlyList<WallStyleDefinition> Own { get; }

    /// <summary>Gets every style of the wall in display order, hidden ones included.</summary>
    public IReadOnlyList<BrowseDefinition<BoulderStyle>> Definitions { get; }

    /// <summary>The styles to offer: all but the hidden ones, plus any hidden one <paramref name="current"/> already has.</summary>
    /// <param name="current">The value being edited or shown.</param>
    /// <returns>The definitions, in display order.</returns>
    public IReadOnlyList<BrowseDefinition<BoulderStyle>> Offered(BoulderStyle current = BoulderStyle.None) =>
        Definitions.Where(d => current.HasFlag(d.Value) || !Own.Any(s => s.Hidden && s.Flag == d.Value)).ToList();

    /// <summary>The styles set in <paramref name="value"/> that this wall has, in display order.</summary>
    /// <param name="value">Any combination.</param>
    /// <returns>Their definitions.</returns>
    public IReadOnlyList<BrowseDefinition<BoulderStyle>> Split(BoulderStyle value) => Definitions.Where(d => value.HasFlag(d.Value)).ToList();

    /// <summary>The definition of one style, or null when the wall has no such style.</summary>
    /// <param name="style">A single style.</param>
    /// <returns>The definition.</returns>
    public BrowseDefinition<BoulderStyle>? Find(BoulderStyle style) => Definitions.FirstOrDefault(d => d.Value == style);

    /// <summary>The names of the styles in <paramref name="value"/>, as the boulders document carries them.</summary>
    /// <param name="value">Any combination.</param>
    /// <returns>The names, or null when none is set.</returns>
    public IReadOnlyList<string>? ToNames(BoulderStyle value) =>
        Split(value) is { Count: > 0 } set ? set.Select(d => d.Label).ToList() : null;

    /// <summary>The styles the document's names stand for; an unknown name is ignored.</summary>
    /// <param name="names">The names, or null.</param>
    /// <returns>The combination.</returns>
    public BoulderStyle FromNames(IEnumerable<string>? names) =>
        (names ?? []).Aggregate(BoulderStyle.None, (acc, name) =>
            acc | (Definitions.FirstOrDefault(d => string.Equals(d.Label, name, StringComparison.OrdinalIgnoreCase))?.Value ?? BoulderStyle.None));
}
