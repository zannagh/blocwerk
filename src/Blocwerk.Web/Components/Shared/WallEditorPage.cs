// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What the page around the wall editor offers in the editor's own rows, because the editor fills the window.</summary>
/// <param name="Photo">Which photo of the wall this is, from 1.</param>
/// <param name="Photos">How many photos the wall has.</param>
/// <param name="CanStep">Whether another photo can be opened now.</param>
/// <param name="Close">Leaves the editor.</param>
/// <param name="Step">Opens the photo this many places further.</param>
/// <param name="Crop">Crops this photo; without a delegate it is not offered.</param>
/// <param name="WallName">What the wall is called, or what one does in the window that is for one task.</param>
public sealed record WallEditorPage(int Photo, int Photos, bool CanStep, EventCallback Close, EventCallback<int> Step, EventCallback Crop, string? WallName = null)
{
    /// <summary>The word for leaving the editor.</summary>
    public string LeaveWord { get; init; } = "Done";

    /// <summary>The only tools it offers, by the ids of the toolbar's items; null: all there are.</summary>
    public IReadOnlyList<string>? Tools { get; init; }

    /// <summary>What a wide screen calls the menu More.</summary>
    public string MoreWord => Tools is null ? "Wall" : "More";

    /// <summary>The page's own saving, for which nothing needs to have changed; without a delegate the editor saves its changes.</summary>
    public EventCallback Save { get; init; }

    /// <summary>The word on the button for <see cref="Save"/>.</summary>
    public string SaveWord { get; init; } = "Save";

    /// <summary>Whether it offers a tool.</summary>
    /// <param name="id">The id of the toolbar's item.</param>
    /// <returns>True if so.</returns>
    public bool Offers(string id) => Tools is null || Tools.Contains(id);
}
