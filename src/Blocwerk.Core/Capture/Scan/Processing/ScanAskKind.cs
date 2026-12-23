// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>What the wall's admins are asked to do about a scan's 3D model: the words of their notification.</summary>
public enum ScanAskKind
{
    /// <summary>Nothing about the model is unclear; it only needs a person's confirmation.</summary>
    Confirm = 0,

    /// <summary>The scan has doubts, but nothing to choose from: check it, or scan again.</summary>
    Check = 1,

    /// <summary>Some pieces may belong to the wall: choose.</summary>
    Choose = 2,
}
