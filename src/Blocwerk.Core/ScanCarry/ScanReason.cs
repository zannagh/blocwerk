// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>Why a scan update does not link a pair the photo matcher picked.</summary>
public enum ScanReason
{
    /// <summary>The photo matcher is unsure: low confidence, moved, or a last-resort pick.</summary>
    PhotoUnsure = 0,

    /// <summary>The colours do not fit.</summary>
    Colour = 1,

    /// <summary>The pick is far from the old spot on the wall, and another new hold is at that spot.</summary>
    SpotDiffers = 2,

    /// <summary>The sizes are extremely different.</summary>
    Size = 3,

    /// <summary>The two photos that show the hold put it at spots far apart.</summary>
    PhotosDisagree = 4,

    /// <summary>
    /// Not the scan's doubt: a detection dropped as inside the old hold looks like that hold found again, but boulders use
    /// the hold, so it is offered rather than linked (<see cref="Services.TriageFit"/>).
    /// </summary>
    FitsKeptHold = 5,
}
