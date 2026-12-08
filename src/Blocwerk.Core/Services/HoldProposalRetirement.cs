// <copyright file="HoldProposalRetirement.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// Keeping the pending proposals tidy now that a search no longer deletes them: after a model's pass, every pending
/// proposal of a SUPERSEDED model is retired, and of two pending proposals on the same spot the weaker one is retired.
/// A retirement is a status (<see cref="HoldProposalStatus.Retired"/>, with its time), not a delete: nothing is lost and
/// the spot can be proposed again.
/// </summary>
internal static class HoldProposalRetirement
{
    /// <summary>What to retire after a pass over <paramref name="modelId"/>.</summary>
    /// <remarks>
    /// The merge matches spots only within one model, so every pending proposal of another (superseded) model is retired:
    /// left pending it would be a twin of the new pass's row on the same hold.
    /// </remarks>
    /// <param name="pending">The wall's pending proposals after the merge (the new rows included).</param>
    /// <param name="modelId">The model the pass searched.</param>
    /// <returns>The proposals to retire.</returns>
    public static List<HoldProposal> Plan(IReadOnlyList<HoldProposal> pending, Guid modelId)
    {
        var retired = new List<HoldProposal>();
        var kept = new List<HoldProposal>();
        foreach (var p in pending.Where(p => p.GeometryModelId == modelId).OrderByDescending(p => p.Views).ThenByDescending(p => p.Confidence).ThenBy(p => p.Id))
        {
            (kept.Any(k => Near(k, p)) ? retired : kept).Add(p);
        }

        retired.AddRange(pending.Where(p => p.GeometryModelId != modelId));
        return retired;
    }

    /// <summary>Retires the proposals (tracked rows; saved by the caller).</summary>
    /// <param name="retired">What to retire.</param>
    public static void Apply(IReadOnlyList<HoldProposal> retired)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var proposal in retired)
        {
            proposal.Status = HoldProposalStatus.Retired;
            proposal.ReviewedAt = now;
            proposal.ReviewedByUserId = null;
        }
    }

    private static bool Near(HoldProposal a, HoldProposal b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2))
        <= Math.Max(HoldProposalService.SameSpotMinMm, 0.5 * Math.Max(a.SizeMm, b.SizeMm));
}
