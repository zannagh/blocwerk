// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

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
    public static HoldEdit? Of(ShapePoint? pull, Guid? productId, ShapePoint? squeeze) =>
        pull is null && productId is null && squeeze is null ? null : new HoldEdit
        {
            X = 0,
            Y = 0,
            Radius = 0,
            KeepGeometry = true,
            Pull = pull is null ? FieldUpdate<ShapePoint?>.Keep : FieldUpdate<ShapePoint?>.Set(pull),
            Product = productId is null ? FieldUpdate<Guid?>.Keep : FieldUpdate<Guid?>.Set(productId),
            Squeeze = squeeze is null ? FieldUpdate<ShapePoint?>.Keep : FieldUpdate<ShapePoint?>.Set(squeeze),
        };
}
