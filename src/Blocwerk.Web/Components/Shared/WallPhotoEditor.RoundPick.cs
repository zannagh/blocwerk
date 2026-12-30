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

    // The round hold as the pick left it, with its starting outline.
    private Hold? roundAsPicked;

    private Guid? ShapeEditHoldId
    {
        get => shapeEditHoldId;
        set
        {
            if (value != shapeEditHoldId)
            {
                LetRoundAgain();
            }

            shapeEditHoldId = value;
        }
    }

    private void GiveStartingOutline(Hold hold)
    {
        EnsureSnapshot();      // while it is round: Discard goes back to that
        CloseHistoryStep();
        hold.ShapePoints = ShapePoint.DefaultOctagon(hold.Radius);
        editHistory?.Accept(hold);
        roundAsPicked = hold.Clone();
    }

    // Also before a save, which would write the starting outline with any other change of the hold.
    private void LetRoundAgain()
    {
        if (roundAsPicked is not { } opened)
        {
            return;
        }

        roundAsPicked = null;
        if (HoldById(opened.Id) is not { } hold
            || HoldFields.Differences(opened, hold).Overlaps([nameof(Hold.ShapePoints), nameof(Hold.ShapeControlPoints)]))
        {
            return;
        }

        CloseHistoryStep();
        hold.ShapePoints = null;
        editHistory?.Accept(hold);
        shapeEditHoldId = null;
    }
}
