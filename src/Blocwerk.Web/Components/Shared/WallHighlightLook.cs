// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// How a highlighted hold is marked: by a colour, a kind of line and a sign, so colour is never alone. The one place for
/// both the photo (wall-dark-marks.js) and the chip.
/// </summary>
/// <param name="Color">The colour of the outline, and behind the sign.</param>
/// <param name="Dash">The outline's dashes in css pixels; empty for a full line.</param>
/// <param name="Sign">The sign as an svg path in a box of 24; empty for a chip with a patch of the colour instead.</param>
public sealed record WallHighlightLook(string Color, IReadOnlyList<int> Dash, string Sign)
{
    /// <summary>The hold itself has the colour, not only its outline.</summary>
    public bool Painted { get; init; }
}
