// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Where a hold scan stands. The numbers are stored.</summary>
public enum HoldScanStatus
{
    Uploading = 0,

    /// <summary>Every file's hash was checked from what is stored.</summary>
    Complete = 1,

    Deleted = 2,

    /// <summary>Brought back from its record, but its files are missing or not what the record says.</summary>
    Broken = 3,
}
