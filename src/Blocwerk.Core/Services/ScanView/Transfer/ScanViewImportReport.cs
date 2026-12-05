// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>
/// The result of a scan view import. <see cref="Applied"/> is true only when a real run wrote. A real run writes nothing
/// while any item is refused or <see cref="FatalErrors"/> is not empty; a write that fails takes back every file it stored.
/// </summary>
/// <param name="DryRun">Whether it only checked.</param>
/// <param name="Applied">Whether it wrote.</param>
/// <param name="Items">Each zoom and mesh with its outcome.</param>
/// <param name="FilesWritten">How many files were (or would be) stored.</param>
/// <param name="FatalErrors">What stopped it as a whole.</param>
/// <param name="ReplacedZoomIds">The target's zooms the package's replace (made for the same photo under another id).</param>
public sealed record ScanViewImportReport(
    bool DryRun,
    bool Applied,
    IReadOnlyList<ScanViewImportItem> Items,
    int FilesWritten,
    IReadOnlyList<string> FatalErrors,
    IReadOnlyList<Guid>? ReplacedZoomIds = null);
