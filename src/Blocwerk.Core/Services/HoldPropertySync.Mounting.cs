// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>The live-edit propagation of what belongs to the physical hold: its pull direction and its product.</summary>
public static partial class HoldPropertySync
{
    /// <summary>
    /// Copies the product, the pull direction and the squeeze axis onto a linked twin when the edit changed them. The twin is on another panel photo, maybe of
    /// another aspect, so the vector is converted through the photos' pixel sizes (<see cref="HoldPullConversion"/>);
    /// without them it is copied as it is.
    /// </summary>
    /// <param name="before">The edited hold before the edit.</param>
    /// <param name="edited">The edited hold after it.</param>
    /// <param name="target">The twin.</param>
    /// <param name="photoSizes">Pixel sizes of the panel photos by panel id, or null.</param>
    /// <returns>Whether the twin changed.</returns>
    public static bool CopyChangedMounting(
        Hold before, Hold edited, Hold target, IReadOnlyDictionary<Guid, (int Width, int Height)>? photoSizes = null)
    {
        var shape = (target.HoldProductId, target.SetMemberId);
        var product = before.HoldProductId != edited.HoldProductId && target.HoldProductId != edited.HoldProductId;
        if (product)
        {
            target.HoldProductId = edited.HoldProductId;
        }

        product |= CopyPlaceInProduct(before, edited, target);

        return CopyChangedPull(before, edited, target, photoSizes) | CopyChangedSqueeze(before, edited, target, photoSizes)
            | CopyChangedGrip(before, edited, target, shape != (target.HoldProductId, target.SetMemberId)) | product;
    }

    // The turn is an angle on the photo, copied as it is, and of one shape: a twin that got another product or set hold takes
    // the edited hold's, none included. The hand and the arrow choice are of the mounted hold and only follow their own changes.
    private static bool CopyChangedGrip(Hold before, Hold edited, Hold target, bool reshaped)
    {
        var was = (target.TurnDeg, target.TurnFrameId, target.ForHand, target.UseWallArrow);
        var said = (before.TurnDeg, before.TurnFrameId) != (edited.TurnDeg, edited.TurnFrameId);
        var sameShape = target.HoldProductId == edited.HoldProductId && (target.SetMemberId ?? edited.SetMemberId) == edited.SetMemberId;
        if ((said || reshaped) && sameShape)
        {
            (target.TurnDeg, target.TurnFrameId) = (edited.TurnDeg, edited.TurnFrameId);
        }

        if (before.ForHand != edited.ForHand)
        {
            target.ForHand = edited.ForHand;
        }

        if (before.UseWallArrow != edited.UseWallArrow)
        {
            target.UseWallArrow = edited.UseWallArrow;
        }

        return was != (target.TurnDeg, target.TurnFrameId, target.ForHand, target.UseWallArrow);
    }

    private static bool CopyPlaceInProduct(Hold before, Hold edited, Hold target)
    {
        var changed = before.HoldProductId != edited.HoldProductId
            || before.SetMemberId != edited.SetMemberId || before.Mount != edited.Mount;
        if (!changed || target.HoldProductId != edited.HoldProductId || (target.SetMemberId == edited.SetMemberId && target.Mount == edited.Mount))
        {
            return false;
        }

        (target.SetMemberId, target.Mount) = (edited.SetMemberId, edited.Mount);
        return true;
    }

    private static bool CopyChangedSqueeze(
        Hold before, Hold edited, Hold target, IReadOnlyDictionary<Guid, (int Width, int Height)>? photoSizes)
    {
        if (before.SqueezeDx == edited.SqueezeDx && before.SqueezeDy == edited.SqueezeDy)
        {
            return false;
        }

        var (dx, dy) = (target.SqueezeDx, target.SqueezeDy);
        HoldPullConversion.CopySqueeze(edited, target, photoSizes);
        return dx != target.SqueezeDx || dy != target.SqueezeDy;
    }

    private static bool CopyChangedPull(
        Hold before, Hold edited, Hold target, IReadOnlyDictionary<Guid, (int Width, int Height)>? photoSizes)
    {
        if (before.PullDx == edited.PullDx && before.PullDy == edited.PullDy)
        {
            return false;
        }

        var (dx, dy) = (target.PullDx, target.PullDy);
        HoldPullConversion.CopyPull(edited, target, photoSizes);
        return dx != target.PullDx || dy != target.PullDy;
    }
}
