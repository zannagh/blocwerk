// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The editor's merge and split tools on a training photo: the same outline maths as on a wall, applied to the draft
/// instead of hold rows. The "wall id" the editor passes is the project id. A merged hold remembers both proposals it
/// came from and a cut-off part the one it was cut from, so the bundle can say so. Undo works while nothing was saved
/// since, from this page.
/// </summary>
public sealed partial class TrainingMergeSplitService(TrainingDraftWriter writer, ITrainingUndoSteps? undoSteps = null)
    : IHoldMergeSplitService
{
    public const string StaleMessage = "These labels were saved meanwhile from another page. Load the newest labels first.";

    private readonly ITrainingUndoSteps undo = undoSteps ?? new TrainingPageUndoSteps();

    /// <summary>
    /// The draft stamp the page shows. A merge or split is made from it and refused when the draft was saved since;
    /// after one it is the new stamp. Null takes the current one.
    /// </summary>
    public int? PageStamp { get; set; }

    public async Task<HoldMergePreview> PreviewMergeAsync(Guid wallId, Guid firstId, Guid secondId, CancellationToken ct = default)
    {
        var (labels, aspect, _) = await ReadAsync(wallId, ct);
        var (a, b) = (Find(labels, firstId), Find(labels, secondId));
        var merged = Merged(a, b, firstId, secondId, aspect);
        var kept = OutlineRings.Of(Hold(a)).Area >= OutlineRings.Of(Hold(b)).Area ? firstId : secondId;
        return new HoldMergePreview(kept, Outline(merged.Shape), merged.Bridged, new Dictionary<Guid, int> { [firstId] = 0, [secondId] = 0 }, 0);
    }

    public async Task<HoldToolResult> MergeAsync(Guid wallId, Guid keptId, Guid removedId, CancellationToken ct = default)
    {
        var (_, aspect, proposed) = await ReadAsync(wallId, ct);
        return await ChangeAsync(wallId, keptId, removedId, labels =>
        {
            var (kept, removed) = (Find(labels, keptId), Find(labels, removedId));
            var hold = Hold(kept);
            Merged(kept, removed, keptId, removedId, aspect).Shape.WriteTo(hold);
            FillArrows(hold, removed);
            var label = TrainingHoldMapper.Changed(TrainingHoldMapper.ToLabel(hold, kept)) with { Origins = [.. Origins(kept, proposed).Union(Origins(removed, proposed))] };
            var holds = labels.Holds
                .Where(h => h.Id != removedId)
                .Select(h => h.Id == keptId ? label : h.StackedOnId == removedId ? h with { StackedOnId = keptId } : h)
                .ToList();
            return Touched(labels with { Holds = holds }, kept, removed, label);
        }, ct);
    }

    public async Task<HoldSplitPreview> PreviewSplitAsync(Guid wallId, Guid holdId, IReadOnlyList<NormalizedPoint> stroke, CancellationToken ct = default)
    {
        var (labels, aspect, _) = await ReadAsync(wallId, ct);
        var cut = HoldOutlineBoolean.Split(OutlineRings.Of(Hold(Find(labels, holdId))), Stroke(stroke), aspect, ct);
        return cut.Refusal is { } refusal
            ? new HoldSplitPreview(refusal, null, null, [])
            : new HoldSplitPreview(null, Outline(cut.Larger!), Outline(cut.Smaller!), []);
    }

    public async Task<HoldToolResult> SplitAsync(
        Guid wallId,
        Guid holdId,
        IReadOnlyList<NormalizedPoint> stroke,
        IReadOnlyCollection<Guid> bouldersOnSmallerPart,
        bool? panelLinksToSmaller = null,
        CancellationToken ct = default)
    {
        var (_, aspect, proposed) = await ReadAsync(wallId, ct);
        var partId = Guid.NewGuid();
        return await ChangeAsync(wallId, holdId, partId, labels =>
        {
            var source = Find(labels, holdId);
            var cut = HoldOutlineBoolean.Split(OutlineRings.Of(Hold(source)), Stroke(stroke), aspect, ct);
            if (cut.Refusal is { } refusal)
            {
                throw new UserFacingException(refusal);
            }

            var (larger, smaller) = (Hold(source), Hold(source with { Id = partId }));
            cut.Larger!.WriteTo(larger);
            cut.Smaller!.WriteTo(smaller);
            var kept = TrainingHoldMapper.Changed(TrainingHoldMapper.ToLabel(larger, source)) with { Origins = Origins(source, proposed) };
            var part = TrainingHoldMapper.ToLabel(smaller, null) with { Origins = Origins(source, proposed) };
            var holds = labels.Holds.SelectMany(h => h.Id == holdId ? new[] { kept, part } : [h]).ToList();
            return Touched(labels with { Holds = holds }, source, kept, part);
        }, ct);
    }

    public async Task<ChangeJournalRevertResult> UndoAsync(Guid wallId, Guid batchId, CancellationToken ct = default)
    {
        if (undo.Take(await writer.OwnerIdAsync(ct), wallId, batchId) is not { } step)
        {
            return new ChangeJournalRevertResult(false, batchId, null, [], "There is nothing to undo.");
        }

        var result = await writer.ChangeAsync(wallId, step.Stamp, _ => step.Before, ct);
        if (result.Outcome == TrainingSaveOutcome.Saved)
        {
            PageStamp = result.Stamp;
        }

        return result.Outcome == TrainingSaveOutcome.Saved
            ? new ChangeJournalRevertResult(true, batchId, Guid.NewGuid(), [], null)
            : new ChangeJournalRevertResult(false, batchId, null, [], "The labels changed since, so this can no longer be undone.");
    }

    private async Task<HoldToolResult> ChangeAsync(Guid projectId, Guid keptId, Guid otherId, Func<TrainingLabels, TrainingLabels> change, CancellationToken ct)
    {
        TrainingLabels? before = null;
        // Looked up before the save: a request given up after it must not leave a saved change without its undo.
        var ownerId = await writer.OwnerIdAsync(ct);
        var result = await writer.ChangeAsync(projectId, PageStamp, labels => change(before = labels), ct);
        if (result.Outcome != TrainingSaveOutcome.Saved)
        {
            throw new UserFacingException(result.Outcome == TrainingSaveOutcome.Stale ? StaleMessage : "These labels can no longer be changed here.");
        }

        PageStamp = result.Stamp;
        var batchId = Guid.NewGuid();
        undo.Add(ownerId, projectId, batchId, result.Stamp, before!);
        return new HoldToolResult(batchId, keptId, otherId, 0, 0);
    }

    private async Task<(TrainingLabels Labels, double Aspect, IReadOnlySet<Guid> Proposed)> ReadAsync(Guid projectId, CancellationToken ct) =>
        await writer.ReadAsync(projectId, ct) ?? throw new UserFacingException("There is no such training photo.");
}
