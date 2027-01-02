// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Directions;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Assets.DataDocs;

/// <summary>
/// A document's hold with the directions that count for it. A document is only read, so its <c>pull</c> and <c>squeeze</c>
/// are the counted ones, also for an app that knows nothing of where they come from.
/// </summary>
public static class HoldsDocumentGrip
{
    public static HoldsDocumentHold With(HoldsDocumentHold hold, StoredDirections stored, ShapeDirection? shape = null, PhotoSize? photo = null)
    {
        var counted = HoldDirections.Of(stored, shape, photo);
        return hold with
        {
            Pull = DocumentPoint.Of(counted.Pull?.Dx, counted.Pull?.Dy),
            Squeeze = DocumentPoint.Of(counted.Squeeze?.Dx, counted.Squeeze?.Dy),
            Turn = stored.TurnDeg,
            ForHand = counted.Hand == HoldForHand.NotSaid ? null : counted.Hand.ToString(),
            UseWallArrow = stored.UseWallArrow ? true : null,
        };
    }
}
