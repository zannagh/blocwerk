// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Progress;

/// <summary>Where a wall's 3D scan is on its way to the wall, as the wall's own page tells it.</summary>
public enum ScanProgressStep
{
    /// <summary>Uploaded; nobody has started the processing yet.</summary>
    Received,

    /// <summary>Waits for a 3D runner to take it.</summary>
    Queued,

    /// <summary>A 3D runner works on it.</summary>
    Processing,

    /// <summary>The wall's first 3D model waits for a person to confirm it.</summary>
    ModelWaits,

    /// <summary>Its photos and holds are being put on the wall.</summary>
    Importing,

    /// <summary>The holds are found; an admin checks them and applies.</summary>
    ReviewWaits,

    /// <summary>It stopped with an error.</summary>
    Failed,
}
