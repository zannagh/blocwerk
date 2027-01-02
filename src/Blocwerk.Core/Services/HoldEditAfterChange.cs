// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// What is written again after a hold is marked changed. The first mark forgets the pull, squeeze and product
/// (<see cref="Hold.ForgetMountedHold"/>), also those set in the same save: those belong to the new hold.
/// </summary>
public static class HoldEditAfterChange
{
    /// <summary>The edit that writes the values set in the save and nothing else; null when there is none.</summary>
    /// <param name="pull">The pull direction set in the save, or null.</param>
    /// <param name="productId">The product set in the save, or null.</param>
    /// <param name="squeeze">The squeeze axis set in the save, or null.</param>
    /// <param name="member">The set member of that product, written only along with it.</param>
    /// <param name="mount">How the hold is mounted, written only along with its product.</param>
    /// <param name="turn">The turn set in the save, or null.</param>
    /// <param name="forHand">The hand set in the save, or null.</param>
    /// <param name="useWallArrow">The arrow choice set in the save, or null.</param>
    public static HoldEdit? Of(
        ShapePoint? pull, Guid? productId, ShapePoint? squeeze, Guid? member = null, HoldMounts? mount = null,
        double? turn = null, HoldForHand? forHand = null, bool? useWallArrow = null) =>
        pull is null && productId is null && squeeze is null && turn is null && forHand is null && useWallArrow is null ? null : new HoldEdit
        {
            Turn = turn is null ? FieldUpdate<double?>.Keep : FieldUpdate<double?>.Set(turn),
            ForHand = forHand is null ? FieldUpdate<HoldForHand>.Keep : FieldUpdate<HoldForHand>.Set(forHand.Value),
            UseWallArrow = useWallArrow is null ? FieldUpdate<bool>.Keep : FieldUpdate<bool>.Set(useWallArrow.Value),
            X = 0,
            Y = 0,
            Radius = 0,
            KeepGeometry = true,
            Pull = pull is null ? FieldUpdate<ShapePoint?>.Keep : FieldUpdate<ShapePoint?>.Set(pull),
            Product = productId is null ? FieldUpdate<Guid?>.Keep : FieldUpdate<Guid?>.Set(productId),
            Squeeze = squeeze is null ? FieldUpdate<ShapePoint?>.Keep : FieldUpdate<ShapePoint?>.Set(squeeze),
            SetMember = productId is null || member is null ? FieldUpdate<Guid?>.Keep : FieldUpdate<Guid?>.Set(member),
            Mount = productId is null || mount is null ? FieldUpdate<HoldMounts?>.Keep : FieldUpdate<HoldMounts?>.Set(mount),
        };
}
