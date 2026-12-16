// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>One row of the demo look-over page, as the admin edits it.</summary>
/// <param name="item">The name or photo, with the choice stored for it.</param>
public sealed class DemoLookOverRow(DemoLookOverItem item)
{
    /// <summary>The name or photo on the list.</summary>
    public DemoLookOverItem Item { get; } = item;

    /// <summary>The new name the admin typed; empty for none.</summary>
    public string? Replacement { get; set; } = item.Replacement;

    /// <summary>What the admin chose for a photo.</summary>
    public DemoPhotoChoice Photo { get; set; } = item.Photo;

    /// <summary>Whether the row is to be saved: changed since it was loaded, or a new photo (saving confirms its choice).</summary>
    public bool Changed =>
        Item.New || Photo != Item.Photo || DemoLookOverRules.Clean(Replacement) != DemoLookOverRules.Clean(Item.Replacement);

    /// <summary>The row as a decision to save.</summary>
    /// <returns>The edit.</returns>
    public DemoLookOverEdit Edit() => new(Item.Kind, Item.Original, Replacement, Photo);
}
