// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>What one load of the boulder page's panels read, complete before any of it is shown.</summary>
/// <param name="Generation">The earlier generation it was read for ("Then"); null for today's wall.</param>
/// <param name="Live">The panels to show; none leaves the page with the wall's single photo.</param>
internal sealed record BoulderPanels(int? Generation, List<WallPanelInfo> Live)
{
    /// <summary>Gets the marked holds per panel: null, never empty (see the invariant on the page's field).</summary>
    public Dictionary<Guid, IReadOnlyList<PanelHold>>? HoldsByPanel { get; init; }

    /// <summary>Gets type and usage of every marked hold, linked twins included.</summary>
    public Dictionary<Guid, (HoldType Type, HoldUsage Usage)> Types { get; init; } = [];

    /// <summary>Gets the panel to open on: the one with the most marked holds.</summary>
    public WallPanelInfo? Start { get; init; }

    public PanelCompare? Compare { get; init; }

    /// <summary>Gets a value indicating whether the panels could not be read, so that <see cref="Live"/> says nothing.</summary>
    public bool Failed { get; init; }
}
