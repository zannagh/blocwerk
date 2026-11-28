// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The holds the web revise page pre-selects for a boulder on the wall as it is now, through hold lineage
/// (<c>IBoulderService.GetRevisePrefillAsync</c>).
/// </summary>
/// <param name="Holds">The pre-selected holds of today's wall.</param>
/// <param name="UnmappedCount">The boulder's own holds that map to no current hold (deleted, or nothing to match).</param>
/// <param name="SplitCount">Picks whose hold was later split in two: only one part is ticked, the setter checks both.</param>
/// <param name="StartPanelId">The panel that carries most of the picks, to open on; null without panels.</param>
public sealed record DeviceRevisePrefill(
    IReadOnlyList<DeviceRevisePrefillHold> Holds,
    int UnmappedCount,
    int SplitCount,
    Guid? StartPanelId);
