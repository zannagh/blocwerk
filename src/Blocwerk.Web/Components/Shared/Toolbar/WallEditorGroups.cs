// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared.Toolbar;

/// <summary>
/// Where the toolbar's controls are on a phone: five tools in a bar, each with its relatives behind it, the rare ones
/// under More, the views in the Layers menu. The controls themselves are those of <see cref="ToolbarSpec"/>.
/// </summary>
public static class WallEditorGroups
{
    /// <summary>The tools of the bar. The first of each stands for the group until another one was used.</summary>
    public static IReadOnlyList<(string Name, string[] Items)> Bar { get; } =
    [
        ("Select", ["move"]),
        ("Add", ["add", "delete", "make-actual", "join-virtual"]),
        ("Shape", ["shape", "shape-tilt", "split-hold", "merge-holds"]),
        ("Colour", ["paint", "pipette"]),
        ("Mark", ["mark-changed", "mark-unchanged", "name", "pull"]),
    ];

    /// <summary>In the top row.</summary>
    public static IReadOnlyList<string> Top { get; } = ["undo", "redo"];

    /// <summary>Under More.</summary>
    public static IReadOnlyList<string> More { get; } = ["redetect", "link-panels", "border"];

    /// <summary>In the Layers menu, or replaced by it.</summary>
    public static IReadOnlyList<string> Layers { get; } =
        ["layers", "show-names", "show-incomplete", "show-suggested", "show-border", "show-changes", "usage", "sharp-picture"];

    /// <summary>The word under a tool's sign in the bar, where its label is too long.</summary>
    /// <param name="item">The control.</param>
    /// <returns>One or two short words.</returns>
    public static string ShortName(ToolbarItem item) => item.Id switch
    {
        "move" => "Select",
        "add" => "Add",
        "delete" => "Delete",
        "make-actual" => "Make real",
        "join-virtual" => "Join",
        "shape" => "Shape",
        "shape-tilt" => "Tilt",
        "split-hold" => "Split",
        "merge-holds" => "Merge",
        "paint" => "Colour",
        "pipette" => "Copy look",
        "mark-changed" => "Changed",
        "mark-unchanged" => "Unchanged",
        "name" => "Name",
        "pull" => "Pull",
        _ => item.Label,
    };
}
