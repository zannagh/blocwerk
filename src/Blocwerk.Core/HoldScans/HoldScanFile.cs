// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.HoldScans;

/// <summary>The files a scan can have; there are no others.</summary>
public enum HoldScanFile
{
    Scan,
    ModelUsdz,
    ModelGlb,
    Preview,

    /// <summary><c>record.json</c>, written by the server.</summary>
    Record,
}
