// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>One pair the photo matcher picked, as <see cref="ScanObjections"/> looks at it.</summary>
/// <param name="OldId">The old hold.</param>
/// <param name="NewId">The new hold.</param>
/// <param name="Confidence">The matcher's confidence.</param>
/// <param name="Sure">False for a pick the matcher marked as moved or as a last resort.</param>
/// <param name="Colour">How far the colours are apart, the photos' own difference removed; null when not measured.</param>
/// <param name="Clear">The photos alone show one hold (<see cref="ScanSamePlace"/>): an unsure pick or an odd old size is no objection then.</param>
public sealed record ScanPair(Guid OldId, Guid NewId, double Confidence, bool Sure, double? Colour = null, bool Clear = false);
