// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The highlight "Changes": what the last update of the wall did to its holds.</summary>
public static class WallChangesHighlight
{
    private static readonly (HoldChangeKind Kind, string Key, string Name, WallHighlightLook Look)[] Kinds =
    [
        (HoldChangeKind.New, "new", "New", new("#4be394", [], "M12 5v14M5 12h14")),
        (HoldChangeKind.Moved, "moved", "Moved", new("#7cbcff", [7, 3], "M4 12h15M13 6l6 6-6 6")),
        (HoldChangeKind.Changed, "changed", "Changed", new("#ffc94d", [2, 3], "M3 14c3-8 6-8 9-2s6 6 9-2")),
        (HoldChangeKind.NotFound, "lost", "Not found", new("#ffffff", [2, 4], "M8 9a4 4 0 1 1 5.5 3.7c-1 .4-1.5 1.1-1.5 2.3M12 19.5v.01")),
    ];

    /// <summary>The highlight, with every kind in it, also with no hold.</summary>
    /// <param name="holds">The holds by kind; those without one are not asked for.</param>
    /// <returns>The highlight.</returns>
    public static WallHighlight Of(ILookup<HoldChangeKind?, Guid> holds) => new(
        "changes",
        "Changes",
        "What the last wall update found",
        "The last update left nothing to look at",
        "changed",
        [.. Kinds.Select(k => new WallHighlightChip(k.Key, k.Name, k.Name.ToLowerInvariant(), HoldChanges.Describe(k.Kind), k.Look, [.. holds[k.Kind]]))]);
}
