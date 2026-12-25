// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// What was changed while a save was under way. It is not part of that save, so it stays to be saved; and the page may have
/// read the holds again since, so it is put back onto the new ones.
/// </summary>
public partial class WallPhotoEditor
{
    /// <summary>
    /// Called once the lists have forgotten what was saved (<paramref name="saved"/>, under the ids it was sent with) and the
    /// holds have what a mark left of them: <paramref name="changed"/> was found before that.
    /// </summary>
    private void KeepChangedMeanwhile(
        HoldsAsSent asSent, List<(Hold Now, Hold Sent)> changed, HashSet<Guid> saved, HoldBatchOutcome? outcome)
    {
        TakeNewIds(asSent, _deletedHoldIds);
        TakeNewIds(asSent, _markChangedHoldIds);

        // Deleted meanwhile, and the save could not add it: there is nothing to delete.
        _deletedHoldIds.RemoveWhere(DropNewHold);
        Holds.RemoveAll(h => _deletedHoldIds.Contains(h.Id));
        Holds.AddRange([.. _addedHolds.Where(h => !Holds.Contains(h))]);
        foreach (var added in _addedHolds)
        {
            added.StackedOnHoldId = asSent.NewId(added.StackedOnHoldId);
        }

        var nowSaved = saved.Select(asSent.NewId).ToHashSet();
        foreach (var (hold, sent) in changed)
        {
            var pending = nowSaved.Contains(hold.Id) || _updatedHoldIds.Contains(hold.Id);
            if (pending && outcome?.Gone.Contains(hold.Id) != true && HoldById(hold.Id) is { } shown)
            {
                KeepChange(hold, sent, shown, nowSaved.Contains(hold.Id));
            }
        }
    }

    private static void TakeNewIds(HoldsAsSent asSent, HashSet<Guid> ids)
    {
        var now = ids.Select(asSent.NewId).ToList();
        ids.Clear();
        ids.UnionWith(now);
    }

    // The two decisions that go with a hold were forgotten with what was saved: they are made again only if they changed.
    private void KeepChange(Hold hold, Hold sent, Hold shown, bool wasSaved)
    {
        HoldFields.WriteChanges(sent, hold, shown);

        // Two numbers, one value: a mark may have emptied the one that did not change.
        if ((hold.PullDx, hold.PullDy) != (sent.PullDx, sent.PullDy))
        {
            (shown.PullDx, shown.PullDy) = (hold.PullDx, hold.PullDy);
        }

        if ((hold.SqueezeDx, hold.SqueezeDy) != (sent.SqueezeDx, sent.SqueezeDy))
        {
            (shown.SqueezeDx, shown.SqueezeDy) = (hold.SqueezeDx, hold.SqueezeDy);
        }

        if (!wasSaved)
        {
            return;
        }

        _updatedHoldIds.Add(hold.Id);
        if (hold.ShapePoints is null && sent.ShapePoints is not null)
        {
            circleResetIds.Add(hold.Id);
        }

        if (hold.StackedOnHoldId != sent.StackedOnHoldId)
        {
            restackedIds.Add(hold.Id);
        }
    }
}
