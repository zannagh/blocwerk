// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// A photo taken with the scan and the panel it shows. (0, 0) is the wall's centre panel, columns grow to the right and
/// rows downwards. <see cref="Col"/> and <see cref="Row"/> are both sent or both left out (not known yet; set on the web).
/// </summary>
/// <param name="File">The photo, a <c>photos/</c> file listed in <see cref="ScanManifest.Files"/>.</param>
/// <param name="Col">The panel's column, or null.</param>
/// <param name="Row">The panel's row, or null.</param>
public sealed record ScanPanelPhoto(string? File, int? Col, int? Row);
