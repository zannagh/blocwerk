// <copyright file="CandidateDiagnostics.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>One detection an old hold was paired with, in <see cref="OldHoldDiagnostics"/>.</summary>
/// <param name="NewHoldId">The detection (staged hold).</param>
/// <param name="Confidence">The matcher's confidence in the pair.</param>
/// <param name="ResidualPx">The warp field's prediction error, in pixels of the new photo.</param>
/// <param name="Unsure">The matcher marked it as moved or as a last-resort pick.</param>
/// <param name="LookScore">The look check's correlation of the pair, or null when not measured.</param>
/// <param name="SameKind">Whether the two fingerprints are alike, or null when not judged.</param>
/// <param name="Look">The look check's verdict (Same, Unsure, Replaced), or null when not judged.</param>
/// <param name="Mispaired">The detection's spot looked unchanged since the old photo: paired with something that was there before.</param>
/// <param name="Kept">Whether the pair survived to the end of the matching.</param>
public sealed record CandidateDiagnostics(
    Guid NewHoldId,
    double Confidence,
    double ResidualPx,
    bool Unsure,
    double? LookScore,
    bool? SameKind,
    string? Look,
    bool Mispaired,
    bool Kept);
