// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>What an import does (or would do, on a dry run) with one zoom or mesh of a <see cref="ScanViewPackage"/>.</summary>
public enum ScanViewImportOutcome
{
    /// <summary>It is (or would be) added.</summary>
    Add = 0,

    /// <summary>The target has it already (same id, or a zoom for the same panel and photo); left alone.</summary>
    AlreadyThere = 1,

    /// <summary>It does not fit the target; a real import is refused as a whole while anything is refused.</summary>
    Refused = 2,
}
