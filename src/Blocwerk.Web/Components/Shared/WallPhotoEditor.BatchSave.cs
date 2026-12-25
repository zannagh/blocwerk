// <copyright file="WallPhotoEditor.BatchSave.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Saving the pending hold batch: the "Save Changes" button, Ctrl+S and the pre-deploy flush all come through
/// <see cref="SaveBatchAsync"/>, behind one latch.
/// </summary>
public partial class WallPhotoEditor
{
    // Set before the first await of a batch save and cleared after it. Every caller respects it, so one batch can
    // never be sent twice: a second send while the first is in flight would add its new holds again.
    private bool _isSavingBatch;

    private Task SaveChanges() => SaveBatchAsync(includeDestructive: true);

    /// <summary>
    /// Sends the pending batch. <paramref name="includeDestructive"/> false leaves deletions and "Mark as changed"
    /// drafts pending (the pre-deploy flush's adds-and-moves-only scope). Returns false when a save was already under way.
    /// Only what was sent is forgotten afterwards, so an edit made while the save was in flight stays pending.
    /// </summary>
    private async Task<bool> SaveBatchAsync(bool includeDestructive)
    {
        if (_isSavingBatch)
        {
            return false;
        }

        CloseHistoryStep();
        _isSavingBatch = true;
        try
        {
            var added = _addedHolds.ToList();
            var addedIds = added.Select(h => h.Id).ToHashSet();
            var touched = new HashSet<Guid>(_updatedHoldIds);
            var updated = Holds.Where(h => touched.Contains(h.Id) && !addedIds.Contains(h.Id)).ToList();
            List<Guid> deleted = includeDestructive ? [.. _deletedHoldIds] : [];
            List<Guid> markedChanged = includeDestructive ? [.. _markChangedHoldIds] : [];

            var set = SetOnMarkedHolds();
            var restackedNew = added.Where(h => restackedIds.Contains(h.Id)).ToList();
            var afterMark = set.Where(s => markedChanged.Contains(s.Hold.Id)).ToDictionary(s => s.Hold.Id, s => s.Edit);

            var (accepted, outcome) = await SendBatchAsync(added, updated, deleted, markedChanged, afterMark);
            if (!accepted)
            {
                // The host did not save it: everything stays pending, to be saved again or flushed as not saved.
                return true;
            }

            if (MergeSplitOverride is not null)
            {
                // A host's own merge and split undo only while nothing was saved since (Wall Training): no button then.
                mergeTool.LastBatchId = null;
                splitTool.LastBatchId = null;
            }

            ForgetShownUsage();
            touched.UnionWith(addedIds);
            if (outcome is not null)
            {
                added.RemoveAll(h => outcome.NotAdded.Contains(h.Id));
                touched.ExceptWith(outcome.NotAdded);
                touched.ExceptWith(outcome.NotUpdated);
                deleted.RemoveAll(outcome.NotDeleted.Contains);
                markedChanged.RemoveAll(outcome.NotMarked.Contains);
                markedChanged.RemoveAll(outcome.NotAdded.Contains);
                ForgetGone(outcome.Gone);
            }

            _addedHolds.RemoveAll(added.Contains);
            stackMemo = null; // what is saved is drawn in its place by size
            _updatedHoldIds.ExceptWith(touched);
            circleResetIds.ExceptWith(touched);
            restackedIds.ExceptWith(touched);
            _deletedHoldIds.ExceptWith(deleted);
            _markChangedHoldIds.ExceptWith(markedChanged);
            KeepBasesNotSaved(restackedNew, outcome);
            if (outcome is not null)
            {
                // Also a new hold's mark, now under its saved id, and a hold whose values could not be written again.
                _markChangedHoldIds.UnionWith(outcome.NotMarked);
                _updatedHoldIds.UnionWith(outcome.NotUpdated);
                ShowAsStored(outcome);
            }

            RememberSetBeforeMarks(set);
            if (_pendingChanges == 0)
            {
                _snapshotHolds = null;
            }
            else if (outcome is { Complete: false })
            {
                _snapshotHolds = SnapshotOfTheRest(outcome);
            }

            EndHistory();
            return true;
        }
        finally
        {
            _isSavingBatch = false;
        }
    }

    /// <summary>A new hold that was saved without the base it was put on is a changed hold from now on, under its new id.</summary>
    private void KeepBasesNotSaved(List<Hold> added, HoldBatchOutcome? outcome)
    {
        foreach (var hold in added.Where(h => outcome?.NotUpdated.Contains(h.Id) == true))
        {
            _updatedHoldIds.Add(hold.Id);
            restackedIds.Add(hold.Id);
        }
    }

    /// <summary>Holds somebody else removed: nothing about them is to be saved any more.</summary>
    private void ForgetGone(HashSet<Guid> gone)
    {
        _updatedHoldIds.ExceptWith(gone);
        circleResetIds.ExceptWith(gone);
        restackedIds.ExceptWith(gone);
        _deletedHoldIds.ExceptWith(gone);
        _markChangedHoldIds.ExceptWith(gone);
        if (_selectedHoldId is { } selected && gone.Contains(selected))
        {
            _selectedHoldId = null;
        }
    }

    /// <summary>What Discard goes back to when only a part was saved: the holds as they are now, without what is still to be saved.</summary>
    private List<Hold> SnapshotOfTheRest(HoldBatchOutcome outcome)
    {
        var before = (_snapshotHolds ?? []).DistinctBy(h => h.Id).ToDictionary(h => h.Id);
        var rest = Holds.Where(h => !_addedHolds.Any(a => a.Id == h.Id))
            .Select(h => !_updatedHoldIds.Contains(h.Id) ? h.Clone() : before.GetValueOrDefault(h.Id) ?? WithoutUnsaved(h.Clone(), outcome));
        return [.. rest, .. _deletedHoldIds.Where(id => before.ContainsKey(id) && Holds.All(h => h.Id != id)).Select(id => before[id])];
    }

    // A hold that was new in this save, without what the server does not have of it.
    private static Hold WithoutUnsaved(Hold hold, HoldBatchOutcome outcome)
    {
        hold.StackedOnHoldId = null;

        // Marked and then not written again: the mark left it without pull, squeeze and product.
        if (outcome.NotUpdated.Contains(hold.Id) && outcome.Marked.ContainsKey(hold.Id))
        {
            hold.ForgetMountedHold();
        }

        return hold;
    }

    /// <summary>Hands the batch to the host: false when the host rejected it, and what became of it where the host says so.</summary>
    private async Task<(bool Accepted, HoldBatchOutcome? Outcome)> SendBatchAsync(
        List<Hold> added, List<Hold> updated, List<Guid> deleted, List<Guid> markedChanged, Dictionary<Guid, HoldEdit> afterMark)
    {
        if (OnBatchSave.HasDelegate)
        {
            // Only a hold that still has no outline is a reset: one redrawn afterwards saves its new outline.
            var resetToCircle = updated.Where(h => circleResetIds.Contains(h.Id) && h.ShapePoints == null).Select(h => h.Id).ToHashSet();
            var restacked = updated.Concat(added).Select(h => h.Id).Where(restackedIds.Contains).ToHashSet();
            var batch = new BatchChanges([.. added], updated, [.. deleted], [.. markedChanged])
            {
                ResetToCircle = resetToCircle,
                Restacked = restacked,
                AfterMark = afterMark,
                Names = NamesOf([.. updated.Select(h => h.Id), .. deleted, .. markedChanged]),
            };
            await OnBatchSave.InvokeAsync(batch);
            return (!batch.Rejected, batch.Outcome);
        }

        foreach (var h in added)
        {
            await OnHoldAdded.InvokeAsync(h);
        }

        foreach (var h in updated)
        {
            await OnHoldUpdated.InvokeAsync(h);
        }

        foreach (var id in deleted)
        {
            await OnHoldDeleted.InvokeAsync(id);
        }

        // The mark goes through OnMarkHoldModified, never through the hold write, so a marked hold's peripheral and
        // overlap twins are flagged the same way whichever surface asked for it. Geometry first: the flag describes
        // the hold as saved.
        foreach (var id in markedChanged)
        {
            await OnMarkHoldModified.InvokeAsync(id);
        }

        return (true, null);
    }

    private Dictionary<Guid, string> NamesOf(HashSet<Guid> ids) => Holds.Concat(_snapshotHolds ?? [])
        .Where(h => ids.Contains(h.Id) && !string.IsNullOrEmpty(h.Name))
        .DistinctBy(h => h.Id)
        .ToDictionary(h => h.Id, h => h.Name!);
}
