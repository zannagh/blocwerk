// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>One pair the photo matcher picked, as <see cref="ScanObjections"/> looks at it.</summary>
/// <param name="OldId">The old hold.</param>
/// <param name="NewId">The new hold.</param>
/// <param name="Confidence">The matcher's confidence.</param>
/// <param name="Sure">False for a pick the matcher marked as moved or as a last resort.</param>
/// <param name="Colour">How far the colours are apart, the photos' own difference removed; null when not measured.</param>
/// <param name="ChalkColour">
/// As <paramref name="Colour"/>, without the part of the change that moves the colour toward grey (chalk whitens a hold);
/// null when not measured (<see cref="ScanChalk"/>).
/// </param>
/// <param name="LookAgrees">The look check raised nothing about the pair (it was not judged replaced or unsure).</param>
/// <param name="SameSpot">
/// The same-spot rule's link, not the matcher's pick: <paramref name="Confidence"/> is a spot score, so the rules that read
/// matcher certainty (photo unsure, the chalk lift, the shift estimate) skip it; colour (strict), spot and size still apply.
/// </param>
public sealed record ScanPair(
    Guid OldId,
    Guid NewId,
    double Confidence,
    bool Sure,
    double? Colour = null,
    double? ChalkColour = null,
    bool LookAgrees = false,
    bool SameSpot = false);
