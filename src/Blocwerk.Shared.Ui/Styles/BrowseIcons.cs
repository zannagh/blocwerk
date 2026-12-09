// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;

namespace Blocwerk.Shared.Ui.Styles;

/// <summary>The boulder browser's own icons and names (the landing cards'); a style's or hold type's come from its definition.</summary>
public static class BrowseIcons
{
    /// <summary>Four tiles: every boulder.</summary>
    public const string All =
        "<rect x=\"3\" y=\"3\" width=\"7\" height=\"7\" rx=\"1\"/><rect x=\"14\" y=\"3\" width=\"7\" height=\"7\" rx=\"1\"/>"
        + "<rect x=\"3\" y=\"14\" width=\"7\" height=\"7\" rx=\"1\"/><rect x=\"14\" y=\"14\" width=\"7\" height=\"7\" rx=\"1\"/>";

    /// <summary>An open hand: by hold type.</summary>
    public const string HoldTypes =
        "<path d=\"M8 13V5a1.5 1.5 0 0 1 3 0v6\"/><path d=\"M11 11V4a1.5 1.5 0 0 1 3 0v7\"/>"
        + "<path d=\"M14 11V5.5a1.5 1.5 0 0 1 3 0V14a7 7 0 0 1-7 7h-.5a6 6 0 0 1-5-2.7L3 15.5a1.5 1.5 0 0 1 2.4-1.8L8 16\"/>";

    /// <summary>Sparkles: by style.</summary>
    public const string Styles =
        "<path d=\"M12 3l1.8 4.7 4.7 1.8-4.7 1.8L12 16l-1.8-4.7-4.7-1.8 4.7-1.8z\"/>"
        + "<path d=\"M19 15l.8 2.2 2.2.8-2.2.8L19 21l-.8-2.2-2.2-.8 2.2-.8z\"/>";

    /// <summary>A star, as favourites are everywhere else (the list, the boulder page's toggle): the viewer's favourites.</summary>
    public const string Favorites =
        "<path d=\"M12 2.5l2.9 6 6.6.9-4.8 4.6 1.2 6.5L12 17.4l-5.9 3.1 1.2-6.5-4.8-4.6 6.6-.9z\"/>";

    /// <summary>A flag on a summit: the viewer's projects.</summary>
    public const string Projects =
        "<path d=\"M3 21l6.5-11 3.5 5.5 2.5-3.5L21 21z\"/><path d=\"M13 15V3l5 2.5L13 8\"/>";

    /// <summary>The name and icon of a screen or list, for the bar above it.</summary>
    /// <param name="browse">The level.</param>
    /// <param name="styles">The wall's styles; null for the built-in ones.</param>
    /// <param name="holdTypes">The wall's hold types; null for the built-in ones.</param>
    /// <returns>Its name and icon.</returns>
    public static (string Label, string Icon) Describe(
        BoulderBrowse browse, BoulderStyleCatalog? styles = null, BoulderHoldTypeCatalog? holdTypes = null) => browse switch
    {
        { Level: BoulderBrowseLevel.HoldTypes } => ("By Hold Type", HoldTypes),
        { Level: BoulderBrowseLevel.Styles } => ("By Style", Styles),
        { HoldType: { } hold } => (holdTypes ?? BoulderHoldTypeCatalog.BuiltIn).Find(hold) is { } type
            ? (type.Label, type.Icon)
            : ("Hold type", HoldTypes),
        { Style: { } style } => (styles ?? BoulderStyleCatalog.BuiltIn).Find(style) is { } found ? (found.Label, found.Icon) : ("Style", Styles),
        { Mine: BoulderMine.Favorites } => ("Favorites", Favorites),
        { Mine: BoulderMine.Projects } => ("My projects", Projects),
        _ => ("All", All),
    };
}
