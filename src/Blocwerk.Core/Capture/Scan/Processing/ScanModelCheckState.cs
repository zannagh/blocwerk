// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>What there is to check about a scan's proposed 3D model.</summary>
public enum ScanModelCheckState
{
    /// <summary>A model waits for the reader's decision.</summary>
    Waits,

    /// <summary>A model waits, but the wall has another active one by now: it can only be dropped.</summary>
    WallHasOther,

    /// <summary>The model was confirmed: its import runs or is done.</summary>
    Confirmed,

    /// <summary>The model was dropped.</summary>
    Dropped,

    /// <summary>The model was confirmed, but its import failed.</summary>
    ImportFailed,

    /// <summary>The scan is being processed, for the first time or once more.</summary>
    Processing,

    /// <summary>The scan has made no model: not processed yet, or the processing failed.</summary>
    None,

    /// <summary>The wall has no such scan.</summary>
    Gone,

    /// <summary>The reader administers the installation but not the wall, so nothing else is told.</summary>
    NotWallAdmin,
}
