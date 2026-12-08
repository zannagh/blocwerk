// <copyright file="PanelRedetectService.Apply.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Redetect;

/// <summary>
/// Applying a plan. Shapes, new holds and removals are written first, as one save in one journal batch under the
/// wall's hold lock. The merges come last, each through the duplicate review's own merge (its own lock and batch):
/// nothing touches a merged hold afterwards, so every merge stays undoable there.
/// </summary>
public sealed partial class PanelRedetectService
{
    /// <summary>The refusal of a plan whose panel has no live photo any more (removed or replaced since the plan).</summary>
    public const string PanelNotLive = "That panel's photo was removed or replaced since the plan. Re-detect again.";

    /// <summary>The refusal while another update holds the wall's hold lock.</summary>
    public const string Busy = "Another update of this wall's holds (a clean-up, an outline upgrade, a merge or a wall update) is running. Try again in a moment.";

    /// <inheritdoc/>
    public Task<PanelRedetectSummary> ApplyAsync(PanelRedetectPlan plan, CancellationToken ct = default) => ApplyAsync(plan, null, ct);

    /// <inheritdoc/>
    public async Task<PanelRedetectSummary> ApplyAsync(PanelRedetectPlan plan, IReadOnlySet<string>? accepted, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        EnsureSwitchedOn();
        PanelRedetectSummary summary;
        List<string> stale = [];
        var (db, userId) = await OpenForEditorAsync(plan.WallId, ct);
        await using (db)
        {
            using var wallLock = WallHoldWriteLock.TryAcquire(plan.WallId, Busy);
            var (wall, panel) = await LoadPanelAsync(db, plan.WallId, plan.PanelId, ct);
            if (panel is null)
            {
                // A plan made on the panel's photo cannot be applied once the photo is gone or replaced; an empty plan
                // (the panel had no photo when it was planned) still applies nothing.
                return plan.Detections.Count == 0 ? PanelRedetectSummary.Nothing : throw new UserFacingException(PanelNotLive);
            }

            var input = await LoadInputAsync(db, panel, plan.Detections, userId, ct);
            var decisions = RedetectPlanner.Plan(input, options);
            if (accepted is not null)
            {
                // Only what the card showed is written: an answer about a hold that changed since is dropped and reported.
                var (current, _) = await ProposalsAsync(db, panel, input, decisions, ct);
                stale = RedetectProposals.Stale(plan.Proposals, current, accepted);
                accepted = accepted.Except(stale).ToHashSet();
                decisions = RedetectProposals.Accepted(decisions, accepted);
            }

            summary = Summarize(input, decisions);
            if (decisions.Shapes.Count + decisions.NewDetections.Count + decisions.Removed.Count > 0)
            {
                await WriteAsync(db, wall, panel, input, decisions, ct);

                // A new outline drops the hold's 3D shape, which was traced from the old one: it is made again.
                refinement?.Enqueue(plan.WallId, decisions.Shapes.Select(s => s.HoldId));
            }
        }

        var merged = await MergeAsync(plan.WallId, summary.Merges, ct);
        summary = summary with { Merges = merged, FailedMerges = summary.Merges.Count - merged.Count, Stacked = await StackAsync(plan.WallId, accepted, ct), Stale = stale };
        logger.LogInformation(
            "Panel {PanelId} re-detected on wall {WallId} by {UserId}: {Detected} detections, {Shapes} shapes replaced, {Filled} outlines filled, "
            + "{New} new holds, {Removed} removed, {Merged} merged ({Failed} failed), {Review} left for review, {Skipped} skipped, {Stale} answers dropped as stale",
            plan.PanelId, plan.WallId, userId, summary.Detected, summary.BetterShapes, summary.FilledOutlines,
            summary.NewHolds, summary.Removed, merged.Count, summary.FailedMerges, summary.ForReview, summary.Skipped, stale.Count);
        return summary;
    }

    /// <summary>A detection as a new stored hold of the panel, with the colour read off the photo as its proposal.</summary>
    private static Hold NewHold(RedetectDetection detection, WallPanel panel, bool isBase)
    {
        var hold = detection.Shape.Clone();
        hold.Id = Guid.NewGuid();
        hold.Generation = panel.Generation;

        // A large hold with holds on it whose colour the reader could not tell gets no suggestion: the detector's "volume" label is no colour of it.
        hold.Color = isBase && !detection.ColorRead ? null : detection.Color;
        hold.ProposedColor = hold.Color;
        return hold;
    }

    private async Task WriteAsync(
        BlocwerkDbContext db, Wall wall, WallPanel panel, RedetectInput input, RedetectDecisions decisions, CancellationToken ct)
    {
        using var batch = journal?.BeginBatch(BatchLabel, ChangeJournalScopeKind.Wall, wall.Id);
        using var feedScope = FeedScope.Begin(wall.Id, BatchLabel);
        var byId = input.Existing.ToDictionary(e => e.Hold.Id, e => e.Hold);
        foreach (var update in decisions.Shapes)
        {
            RedetectShapes.Apply(byId[update.HoldId], input.Detections[update.Detection].Shape, update.Change);
        }

        var added = decisions.NewDetections.Select(i => NewHold(input.Detections[i], panel, RedetectRules.OnBase(input, i).Count > 0)).ToList();
        db.Holds.AddRange(added);
        if (decisions.Removed.Count > 0)
        {
            // No boulder uses these (the planner's rule), so only lineage rows can still point at them.
            await HoldDeletion.PrepareHoldsForDeleteAsync(db, decisions.Removed, HoldDeleteBoulderPolicy.LeaveUntouched, ct: ct);
            db.Holds.RemoveRange(decisions.Removed.Select(id => byId[id]));
        }

        if (decisions.NewDetections.Count > 0)
        {
            // New holds are not linked to their twins on the neighbour photos yet: the editor has to look at linking again.
            wall.LinksFinalizedGeneration = null;
        }

        // A new hold inside a clearly larger one sits on it, as after any other detection.
        await HoldStacker.StackNewAsync(db, added, ct);
        ct.ThrowIfCancellationRequested();
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Records the accepted stacks through the stack service (its own lock and journal batch); returns how many it wrote.</summary>
    private async Task<int> StackAsync(Guid wallId, IReadOnlySet<string>? accepted, CancellationToken ct)
    {
        var uppers = accepted is null ? [] : RedetectProposals.AcceptedStacks(accepted).Select(s => s.Upper).ToList();
        if (stacks is null || uppers.Count == 0)
        {
            return 0;
        }

        try
        {
            return (await stacks.ApplyAsync(wallId, uppers, ct)).Stacks.Count;
        }
        catch (Exception ex) when (ex is UserFacingException or KioskRestrictedException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Re-detect on wall {WallId}: the accepted stacks could not be recorded", wallId);
            return 0;
        }
    }

    /// <summary>Merges the sure pairs one by one; a pair that cannot be merged any more is left as it is.</summary>
    private async Task<List<RedetectMergeInfo>> MergeAsync(Guid wallId, IReadOnlyList<RedetectMergeInfo> merges, CancellationToken ct)
    {
        var done = new List<RedetectMergeInfo>();
        if (duplicates is null)
        {
            return done;
        }

        foreach (var merge in merges)
        {
            try
            {
                var result = await duplicates.MergeAsync(wallId, merge.KeptId, merge.RemovedId, HoldMergeMode.KeepLeft, ct);
                done.Add(merge with { MovedBoulders = result.MovedBoulders, BatchId = result.BatchId });
            }
            catch (Exception ex) when (ex is UserFacingException or KioskRestrictedException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Re-detect on wall {WallId}: hold {Removed} could not be merged into {Kept}", wallId, merge.RemovedId, merge.KeptId);
            }
        }

        return done;
    }
}
