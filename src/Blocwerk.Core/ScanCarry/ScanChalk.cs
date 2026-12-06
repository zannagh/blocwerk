// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>
/// Chalk on a hold: its colour fades toward grey between two visits, the hue stays. The scan check's colour rule
/// (<see cref="ScanObjections"/>) asks about a pair whose colours are far apart; for a pair the matcher is sure of and the look
/// check agrees with, it measures the change without its fade toward grey, so a chalked hold is not taken for another one.
/// </summary>
public static class ScanChalk
{
    /// <summary>The matcher's confidence from which a pair's colour is judged chalk-tolerant.</summary>
    public const double MinConfidence = 0.9;

    /// <summary>Below this chroma (a*, b* length) the old colour has no hue to keep: the plain distance counts.</summary>
    public const double MinChroma = 5;

    /// <summary>
    /// The colour change <paramref name="change"/> (a*, b*, the photos' own difference removed) without its part toward grey,
    /// seen from the old colour <paramref name="old"/>, down to grey and no further: what is left is the change of hue, any
    /// gain in colour, and any move past grey (another hue altogether).
    /// </summary>
    /// <param name="change">New minus old colour, each photo's general difference removed.</param>
    /// <param name="old">The old hold's colour (a*, b*).</param>
    /// <returns>The chalk-tolerant distance.</returns>
    public static double Distance((double A, double B) change, (double A, double B) old)
    {
        var chroma = Math.Sqrt((old.A * old.A) + (old.B * old.B));
        var plain = Math.Sqrt((change.A * change.A) + (change.B * change.B));
        if (chroma < MinChroma)
        {
            return plain;
        }

        var (ua, ub) = (old.A / chroma, old.B / chroma);
        var radial = (change.A * ua) + (change.B * ub);
        var (ta, tb) = (change.A - (radial * ua), change.B - (radial * ub));

        // Chalk fades at most to grey: a move past grey (toward the opposite hue) counts in full, as does any gain.
        var gain = Math.Max(0, radial);
        var pastGrey = Math.Max(0, -radial - chroma);
        return Math.Sqrt((ta * ta) + (tb * tb) + (gain * gain) + (pastGrey * pastGrey));
    }

    /// <summary>Whether the pair's colour objection is lifted: matcher sure, look check agreeing, chalk-tolerant distance in bounds.</summary>
    /// <param name="pair">The pair.</param>
    /// <returns>Whether its colour counts as the same hold's with more (or less) chalk.</returns>
    public static bool Tolerates(ScanPair pair) =>
        !pair.SameSpot && pair is { Sure: true, LookAgrees: true, Confidence: >= MinConfidence, ChalkColour: { } chalk } && chalk <= ScanObjections.MaxColour;
}
