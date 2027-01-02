// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>Why no piece can be added at the moment.</summary>
public enum LeftOutBlock
{
    /// <summary>Nothing stands in the way.</summary>
    None = 0,

    /// <summary>An update of the wall is open.</summary>
    Update = 1,

    /// <summary>A scan or capture of the wall is being processed.</summary>
    Processing = 2,

    /// <summary>The corrections made since the scan cannot be followed, so where a piece is now is not known.</summary>
    UnknownChanges = 3,

    /// <summary>A failed scan's result is kept and waits to be brought in; a changed model would make it useless.</summary>
    KeptResult = 4,
}
