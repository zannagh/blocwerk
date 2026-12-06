// <copyright file="OldHoldDiagnostics.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>One old hold in <see cref="UpdateDiagnostics"/>: what it was paired with, and what was decided.</summary>
/// <param name="OldHoldId">The old hold.</param>
/// <param name="PanelId">Its panel (old photo).</param>
/// <param name="Name">Its name, if any.</param>
/// <param name="Candidates">The detections it was paired with, by the matcher or the hand-placed merge.</param>
/// <param name="SpotScore">The look score of its predicted spot when it had no twin; null when not measured.</param>
/// <param name="NotFoundOutcome">Why its boulders are marked for review (Replaced, NotFound), or null.</param>
/// <param name="NoTwin">Whether it ended without a twin in the matching (kept in place unless a person links it).</param>
public sealed record OldHoldDiagnostics(
    Guid OldHoldId,
    Guid? PanelId,
    string? Name,
    IReadOnlyList<CandidateDiagnostics> Candidates,
    double? SpotScore,
    string? NotFoundOutcome,
    bool NoTwin)
{
    /// <summary>Gets the decision the quick review recorded (Carried, Changed, Removed).</summary>
    public string? Decision { get; init; }

    /// <summary>Gets the detection the decision links it to, or null (kept in place).</summary>
    public Guid? DecidedNewHoldId { get; init; }

    /// <summary>Gets the decision's reason in plain words.</summary>
    public string? Reason { get; init; }

    /// <summary>Gets why the scan check took the hold's pair apart (asked in the look-over), or null.</summary>
    public ScanObjectionDiagnostics? ScanObjection { get; init; }

    /// <summary>Gets, for a hold the matcher proposed nothing for, the staged detection nearest to its predicted spot, or null.</summary>
    public NearestDetectionDiagnostics? NearestDetection { get; init; }

    /// <summary>Gets what the same-spot rule did with the hold: <see cref="SameSpotLinked"/>, <see cref="SameSpotSeen"/>, or null.</summary>
    public string? SameSpot { get; init; }

    /// <summary>The same-spot rule carried the hold onto the detection on its spot.</summary>
    public const string SameSpotLinked = "linked";

    /// <summary>The same-spot rule saw the hold at its spot with no detection there: kept in place without a question.</summary>
    public const string SameSpotSeen = "seen at its spot";
}
