// <copyright file="ScanObjectionDiagnostics.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.ScanCarry;

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>Why the scan check took an old hold's pair apart, with the numbers its rule weighed (<see cref="ScanObjectionFacts"/>).</summary>
/// <param name="Rule">PhotoUnsure, Colour, SpotDiffers, Size, PhotosDisagree or FitsKeptHold.</param>
/// <param name="Confidence">The photo matcher's confidence.</param>
/// <param name="Sure">Whether the photo matcher was sure.</param>
/// <param name="ColourDistance">How far the pair's colours are apart, each photo's general difference removed.</param>
/// <param name="SpotOffsetMm">How far the pick is from where the old hold should be on the wall.</param>
/// <param name="SizeRatio">The larger to the smaller half size.</param>
/// <param name="TwinsApartMm">For one hold on two photos: how far their two picks are apart.</param>
/// <param name="ChalkColourDistance">The colour distance without the fade toward grey (chalk).</param>
public sealed record ScanObjectionDiagnostics(
    string Rule, double? Confidence, bool? Sure, double? ColourDistance, double? SpotOffsetMm, double? SizeRatio, double? TwinsApartMm,
    double? ChalkColourDistance = null)
{
    /// <summary>The diagnostics of one measured objection.</summary>
    /// <param name="f">The objection's facts (<see cref="ScanObjectionMeasure"/>).</param>
    /// <returns>The same facts with the rule as its name.</returns>
    public static ScanObjectionDiagnostics From(ScanObjectionFacts f) =>
        new(f.Rule.ToString(), f.Confidence, f.Sure, f.Colour, f.SpotOffsetMm, f.SizeRatio, f.TwinsApartMm, f.ChalkColour);

    /// <summary>A question the scan check asked without weighing numbers (a detection that fits a kept hold).</summary>
    public static ScanObjectionDiagnostics RuleOnly(ScanReason rule, double? confidence) => new(rule.ToString(), confidence, null, null, null, null, null);
}
