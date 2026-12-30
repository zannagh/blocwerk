// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The hold the Shape tool has picked. A round one gets an outline, so there is something to drag; that alone is no
/// edit, and one that is let go as it was opened is round again.
/// </summary>
public partial class WallPhotoEditor
{
    private Guid? shapeEditHoldId;

    // The round holds the pick opened, each as it was left with its starting outline.
    private readonly Dictionary<Guid, Hold> startingOutlines = [];

    private Guid? ShapeEditHoldId
    {
        get => shapeEditHoldId;
        set
        {
            var changed = value != shapeEditHoldId;
            shapeEditHoldId = value;
            if (changed)
            {
                LetRoundAgain(stillPicked: value);
            }
        }
    }

    private void GiveStartingOutline(Hold hold)
    {
        EnsureSnapshot();      // while it is round: Discard goes back to that
        CloseHistoryStep();
        hold.ShapePoints = ShapePoint.DefaultOctagon(hold.Radius);
        editHistory?.Accept(hold);
        startingOutlines[hold.Id] = hold.Clone();
    }

    // The hold as it is without the pick: a starting outline nobody dragged is not part of it.
    private Hold CloneAsUnpicked(Hold hold)
    {
        var clone = hold.Clone();
        if (HasStartingOutline(hold))
        {
            clone.ShapePoints = null;
        }

        return clone;
    }

    private bool HasStartingOutline(Hold hold) =>
        hold.ShapePoints is not null
        && startingOutlines.TryGetValue(hold.Id, out var opened)
        && !HoldFields.Differences(opened, hold).Overlaps([nameof(Hold.ShapePoints), nameof(Hold.ShapeControlPoints)]);

    // Also after undo and redo, which can bring a starting outline back, and before a save, which would write it with any
    // other change of the hold.
    private void LetRoundAgain(Guid? stillPicked)
    {
        foreach (var opened in startingOutlines.Values.Where(o => o.Id != stillPicked))
        {
            if (HoldById(opened.Id) is not { } hold || !HasStartingOutline(hold))
            {
                continue;
            }

            CloseHistoryStep();
            hold.ShapePoints = null;
            editHistory?.Accept(hold);
            if (hold.Id == shapeEditHoldId)
            {
                shapeEditHoldId = null;
            }
        }
    }
}
