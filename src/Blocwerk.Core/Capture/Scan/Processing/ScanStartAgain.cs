// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>What "Throw this scan away and start again" would take back from a wall.</summary>
/// <param name="ScanId">The scan that made the wall.</param>
/// <param name="Panels">The panels with a photo.</param>
/// <param name="Holds">The holds.</param>
/// <param name="Angle">The wall's angle from before the scan, which comes back; null when it is not known or was changed since.</param>
/// <param name="Stopped">Why it is not possible now, a sentence of <see cref="StartAgainStops"/>; null when it is.</param>
public sealed record ScanStartAgain(Guid ScanId, int Panels, int Holds, int? Angle, string? Stopped = null);
