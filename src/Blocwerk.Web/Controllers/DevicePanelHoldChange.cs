// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.HoldMoves;

namespace Blocwerk.Web.Controllers;

/// <summary>What the last wall update did to a hold, as the wall editor highlights it.</summary>
/// <param name="Kind">New, Moved, Changed or NotFound. A hold is of one kind at most.</param>
/// <param name="Text">One line to show, for example "Moved 6 cm" or "Not found by the last update".</param>
public sealed record DevicePanelHoldChange(string Kind, string Text)
{
    /// <summary>The change of <paramref name="hold"/>, or null when it stayed as it was.</summary>
    /// <param name="hold">The hold.</param>
    /// <param name="carried">
    /// The panel's holds that have a predecessor, with what was measured. Empty on a panel no update has been through:
    /// there no hold is new.
    /// </param>
    /// <returns>The change by the web editor's rules (<see cref="HoldChanges"/>).</returns>
    public static DevicePanelHoldChange? Of(Hold hold, IReadOnlyDictionary<Guid, CarriedMove?> carried)
    {
        var isNew = carried.Count > 0 && !carried.ContainsKey(hold.Id);
        var move = carried.GetValueOrDefault(hold.Id);
        return HoldChanges.KindOf(hold, isNew, move) is { } kind
            ? new DevicePanelHoldChange(kind.ToString(), HoldChanges.Describe(kind, move))
            : null;
    }
}
