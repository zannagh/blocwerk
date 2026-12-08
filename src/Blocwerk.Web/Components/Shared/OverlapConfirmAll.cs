// <copyright file="OverlapConfirmAll.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// "Confirm all remaining ≥ 90%" of the panel overlap stepper, without the component so it can be tested: confirms every
/// sure match from the current step on whose holds are both free. When some are left out because a hold is already
/// linked, the first press saves what it confirmed (a page closed at that point resumes with it) and asks; the next press
/// finishes and leaves them unlinked.
/// </summary>
public static class OverlapConfirmAll
{
    /// <summary>The confidence from which a match counts as sure.</summary>
    public const double HighConfidence = 0.90;

    /// <summary>Confirms the sure matches, then saves and asks, or finishes.</summary>
    /// <param name="steps">The proposal steps.</param>
    /// <param name="decisions">The decision per step, filled in place.</param>
    /// <param name="manualLinks">Links the user marked by hand.</param>
    /// <param name="removed">Neighbour holds marked as gone.</param>
    /// <param name="from">The current step.</param>
    /// <param name="skipShown">The skip was already said once: finish now.</param>
    /// <param name="onConfirmed">Called with each step it confirms.</param>
    /// <param name="saveProgress">Saves the outcome so far.</param>
    /// <param name="finish">Finishes the panel.</param>
    /// <returns>The steps left out because a hold was taken, and whether it finished.</returns>
    public static async Task<(IReadOnlyList<int> Skipped, bool Finished)> RunAsync(
        IReadOnlyList<OverlapProposalDto> steps,
        ConfirmedLink?[] decisions,
        IReadOnlyCollection<ConfirmedLink> manualLinks,
        IReadOnlySet<Guid> removed,
        int from,
        bool skipShown,
        Action<int> onConfirmed,
        Func<Task> saveProgress,
        Func<Task> finish)
    {
        var skipped = new List<int>();
        for (var i = from; i < steps.Count; i++)
        {
            var p = steps[i];
            if (p.Confidence < HighConfidence || decisions[i] is not null || removed.Contains(p.HoldAId))
            {
                continue;
            }

            if (NewHoldTaken(decisions, manualLinks, p.HoldBId, i) || NeighbourHoldTaken(decisions, manualLinks, p.HoldAId, i))
            {
                skipped.Add(i);
                continue;
            }

            decisions[i] = new ConfirmedLink(p.HoldAId, p.HoldBId, Moved: false);
            onConfirmed(i);
        }

        if (skipped.Count > 0 && !skipShown)
        {
            await saveProgress();
            return (skipped, false);
        }

        await finish();
        return (skipped, true);
    }

    /// <summary>What the stepper says after a first press that left matches out.</summary>
    /// <param name="count">How many were left out.</param>
    /// <returns>The text.</returns>
    public static string SkippedText(int count) =>
        $"{count} match{(count == 1 ? " was" : "es were")} not confirmed: one of {(count == 1 ? "its" : "their")} holds is " +
        "already linked to another hold — here is the first. Decide it, or press confirm all again to leave them unlinked.";

    /// <summary>Whether another link already claims this new-panel hold (decisions and hand-made links; one step excepted).</summary>
    /// <param name="decisions">The decisions per step.</param>
    /// <param name="manualLinks">Links marked by hand.</param>
    /// <param name="newHoldId">The new-panel hold.</param>
    /// <param name="exceptIndex">The step being decided, which does not count (-1 for none).</param>
    /// <returns>True when it is taken.</returns>
    public static bool NewHoldTaken(ConfirmedLink?[] decisions, IEnumerable<ConfirmedLink> manualLinks, Guid newHoldId, int exceptIndex) =>
        Taken(decisions, exceptIndex, d => d.NewHoldId == newHoldId) || manualLinks.Any(l => l.NewHoldId == newHoldId);

    /// <summary>A neighbour hold is the same as at most one hold of the new photo: one link per hold and photo.</summary>
    /// <param name="decisions">The decisions per step.</param>
    /// <param name="manualLinks">Links marked by hand.</param>
    /// <param name="neighbourHoldId">The neighbour hold.</param>
    /// <param name="exceptIndex">The step being decided, which does not count (-1 for none).</param>
    /// <returns>True when it is taken.</returns>
    public static bool NeighbourHoldTaken(ConfirmedLink?[] decisions, IEnumerable<ConfirmedLink> manualLinks, Guid neighbourHoldId, int exceptIndex) =>
        Taken(decisions, exceptIndex, d => d.NeighborHoldId == neighbourHoldId) || manualLinks.Any(l => l.NeighborHoldId == neighbourHoldId);

    private static bool Taken(ConfirmedLink?[] decisions, int exceptIndex, Func<ConfirmedLink, bool> claims)
    {
        for (var i = 0; i < decisions.Length; i++)
        {
            if (i != exceptIndex && decisions[i] is { } d && claims(d))
            {
                return true;
            }
        }

        return false;
    }
}
