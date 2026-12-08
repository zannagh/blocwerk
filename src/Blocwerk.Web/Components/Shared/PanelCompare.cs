// <copyright file="PanelCompare.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The older state of a wall for the viewer's comparison slider: its panels and the boulder's holds on them. It is drawn
/// left of the line; the viewer's own photo ("Now") is right of it.
/// </summary>
/// <param name="Panels">The live panels of that state.</param>
/// <param name="HoldsByPanel">The boulder's holds per panel id of that state.</param>
/// <param name="Types">The boulder's type and usage per hold id.</param>
/// <param name="MissingHolds">The boulder's holds that have no row in that state.</param>
public sealed record PanelCompare(
    IReadOnlyList<WallPanelInfo> Panels,
    IReadOnlyDictionary<Guid, List<PanelHold>> HoldsByPanel,
    IReadOnlyDictionary<Guid, (HoldType Type, HoldUsage Usage)> Types,
    int MissingHolds)
{
    /// <summary>The panel at the same place of the wall, or null when that state had none there.</summary>
    public WallPanelInfo? PanelAt(int col, int row) => Panels.FirstOrDefault(p => p.Col == col && p.Row == row);

    /// <summary>Whether the boulder has a hold at that place in this state.</summary>
    public bool HasHoldsAt(int col, int row) => PanelAt(col, row) is { } panel && HoldsByPanel.ContainsKey(panel.Id);
}
