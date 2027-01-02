// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>Writes what an edit says about a hold's turn, hand and arrow choice. Called after its product is written.</summary>
internal static class HoldGripWriter
{
    /// <exception cref="UserFacingException">The turn is not a number.</exception>
    public static void Write(Hold hold, Hold before, HoldEdit edit)
    {
        if (edit.Turn.HasValue)
        {
            if (edit.Turn.Value is { } degrees && !double.IsFinite(degrees))
            {
                throw new UserFacingException("That turn is not a number of degrees.");
            }

            hold.SetTurn(edit.Turn.Value);
        }
        else if (hold.HoldProductId != before.HoldProductId || hold.SetMemberId != before.SetMemberId)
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
