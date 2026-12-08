// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Redetect;

namespace Blocwerk.Web.Controllers;

/// <summary>One card of a re-detect plan.</summary>
/// <param name="Key">The proposal's key; accept it by sending it in <c>accepted</c>.</param>
/// <param name="Kind">BetterShape, HandShape, Split, Merge, Stack, NewHold, …</param>
/// <param name="HoldId">The stored hold it is about, if any.</param>
/// <param name="OtherHoldIds">The other stored holds it involves (a merge's partners).</param>
/// <param name="Detections">The indexes of the detections it comes from.</param>
/// <param name="Safe">True when the web accepts it by default.</param>
/// <param name="Score">The detector's score.</param>
/// <param name="Doubt">Why the detected shape is likely worse than what is stored (None when it is not).</param>
/// <param name="Earlier">What was answered at this spot before, for a new hold; null when nothing was.</param>
public sealed record DeviceRedetectProposal(
    string Key,
    string Kind,
    Guid? HoldId,
    IReadOnlyList<Guid> OtherHoldIds,
    IReadOnlyList<int> Detections,
    bool Safe,
    double Score,
    string Doubt,
    RedetectEarlier? Earlier)
{
    /// <summary>The card of <paramref name="proposal"/>.</summary>
    public static DeviceRedetectProposal From(RedetectProposal proposal) =>
        new(
            proposal.Key,
            proposal.Kind.ToString(),
            proposal.HoldId,
            proposal.OtherHoldIds,
            proposal.Detections,
            proposal.Safe,
            proposal.Score,
            proposal.Doubt.ToString(),
            proposal.Earlier);
}
