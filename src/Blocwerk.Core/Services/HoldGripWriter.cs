// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts.Grips;

namespace Blocwerk.Core.Services;

/// <summary>Writes what an edit says about a hold's turn, hand and arrow choice. Called after its product is written.</summary>
internal static class HoldGripWriter
{
    /// <exception cref="UserFacingException">The turn is not a number.</exception>
    public static async Task WriteAsync(BlocwerkDbContext db, Hold hold, Hold before, HoldEdit edit)
    {
        var otherShape = hold.HoldProductId != before.HoldProductId || hold.SetMemberId != before.SetMemberId;
        if (edit.Turn.HasValue)
        {
            if (edit.Turn.Value is { } degrees && !double.IsFinite(degrees))
            {
                throw new UserFacingException("That turn is not a number of degrees.");
            }

            // The same turn sent back, as by an editor that sends the whole state, keeps the frame it was set on.
            var (was, frame) = (hold.TurnDeg, hold.TurnFrameId);
            hold.SetTurn(edit.Turn.Value);
            if (hold.TurnDeg is not null)
            {
                hold.TurnFrameId = !otherShape && hold.TurnDeg == was ? frame : await ShownShape.FrameAsync(db, hold);
            }
        }
        else if (otherShape)
        {
            // Another shape: the turn was of the one before.
            hold.SetTurn(null);
        }

        if (edit.ForHand.HasValue && !Enum.IsDefined(edit.ForHand.Value))
        {
            throw new UserFacingException("That is not a hand.");
        }

        hold.ForHand = edit.ForHand.Or(hold.ForHand);
        hold.UseWallArrow = edit.UseWallArrow.Or(hold.UseWallArrow);
    }
}
