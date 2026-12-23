// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>Why a person is asked about the 3D model a scan made, instead of the scan going on by itself.</summary>
public enum ScanAskReason
{
    /// <summary>The scan's report does not say enough to know: a list is missing, or a surface has no edges.</summary>
    ReportIncomplete = 0,

    /// <summary>Pieces that may belong to the wall: a person chooses.</summary>
    UnsurePieces = 1,

    /// <summary>The scan stops along a surface's edge; the wall may go on there.</summary>
    ScanEnds = 2,

    /// <summary>Something large was left out for a reason that does not rule out climbing wall.</summary>
    LeftOut = 3,

    /// <summary>The scan has a note about a doubt that none of the others covers.</summary>
    Warnings = 4,

    /// <summary>The main surface's angle is not known, or none a wall can have.</summary>
    Angle = 5,

    /// <summary>The wall has a photo, a hold, a boulder or a segment already.</summary>
    ContentOnWall = 6,

    /// <summary>Another update of the wall is open.</summary>
    OpenUpdate = 7,

    /// <summary>A person was asked about this scan's model before (they may have discarded it).</summary>
    AskedBefore = 8,

    /// <summary>The wall was started again from this scan: the same result would give the same model once more.</summary>
    StartedAgain = 9,

    /// <summary>Who started the processing does not administer the wall.</summary>
    NotWallAdmin = 10,

    /// <summary>What starting again needs could not be written down.</summary>
    NotRecorded = 11,
}
