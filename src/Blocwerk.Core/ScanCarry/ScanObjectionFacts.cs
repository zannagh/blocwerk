// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>
/// Why the scan check asked about a pair, with the numbers its rule weighed (<see cref="ScanObjections"/>), for the update
/// diagnostics. Measured after the decision, from the same inputs; it never changes one.
/// </summary>
/// <param name="Rule">The rule that objected.</param>
/// <param name="Confidence">The photo matcher's confidence (objected below <see cref="ScanObjections.MinConfidence"/>).</param>
/// <param name="Sure">Whether the photo matcher was sure.</param>
/// <param name="Colour">How far the pair's colours are apart after each photo's general difference (above <see cref="ScanObjections.MaxColour"/>).</param>
/// <param name="SpotOffsetMm">How far the pick is from where the old hold should be (above <see cref="ScanObjections.FarMm"/>).</param>
/// <param name="SizeRatio">The larger to the smaller half size (above <see cref="ScanObjections.MaxSizeRatio"/>).</param>
/// <param name="TwinsApartMm">For two photos of one hold: how far their two picks are apart (above <see cref="ScanObjections.MaxApartMm"/>).</param>
/// <param name="ChalkColour">The colour distance without the fade toward grey (<see cref="ScanChalk"/>).</param>
public sealed record ScanObjectionFacts(
    ScanReason Rule, double? Confidence, bool? Sure, double? Colour, double? SpotOffsetMm, double? SizeRatio, double? TwinsApartMm, double? ChalkColour = null);
