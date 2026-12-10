// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>
/// One merge on the hold products page, in steps: picking the target only selects it, "Merge…" asks, and only the
/// confirm merges. A merge cannot be undone, so a select's change event (arrow keys on a focused select, a misclick)
/// must never be the merge.
/// </summary>
public sealed class HoldMergeChoice
{
    /// <summary>The picked target, or null.</summary>
    public Guid? Target { get; private set; }

    /// <summary>True while the confirm is shown.</summary>
    public bool Confirming { get; private set; }

    /// <summary>The holds the merge moves, as counted when it was asked for.</summary>
    public int HoldCount { get; private set; }

    /// <summary>Picks a target (or none, for an empty value). Never merges; it closes an open confirm.</summary>
    /// <param name="value">The select's value.</param>
    public void Pick(string? value)
    {
        Target = Guid.TryParse(value, out var id) ? id : null;
        Confirming = false;
    }

    /// <summary>Opens the confirm for the picked target, with the holds it moves. False when no target is picked.</summary>
    /// <param name="holdCount">How many holds the merge moves.</param>
    /// <returns>Whether the confirm is open.</returns>
    public bool Ask(int holdCount)
    {
        Confirming = Target is not null;
        HoldCount = holdCount;
        return Confirming;
    }

    /// <summary>The target to merge into, once confirmed; null without an open confirm. Closes the choice.</summary>
    /// <returns>The target, or null.</returns>
    public Guid? Confirm()
    {
        var target = Confirming ? Target : null;
        Reset();
        return target;
    }

    /// <summary>Drops the choice.</summary>
    public void Reset()
    {
        Target = null;
        Confirming = false;
        HoldCount = 0;
    }
}
