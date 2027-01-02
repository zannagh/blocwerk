// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Directions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// What counts for a hold where that is not what it stores: a direction from its 3D shape. Only to show: an update
/// writes the stored values.
/// </summary>
/// <param name="Pull">The pull direction that counts.</param>
/// <param name="Squeeze">The squeeze axis that counts.</param>
/// <param name="ForHand">The hand to show.</param>
/// <param name="From">Where the pull comes from: "Scan" or "Wall"; absent without one.</param>
public sealed record DeviceCountedDirections(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ShapePoint? Pull,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ShapePoint? Squeeze,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ForHand,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? From)
{
    /// <summary>The counted values of <paramref name="hold"/>, or null when its stored ones are the whole answer.</summary>
    public static DeviceCountedDirections? Of(Hold hold, ShapeDirection? shape, PhotoSize? photo)
    {
        var counted = HoldDirections.Of(StoredDirections.Of(hold), shape, photo);
        if (!counted.UsesShape && counted.Hand == hold.ForHand)
        {
            return null;
        }

        return new(
            counted.Pull,
            counted.Squeeze,
            counted.Hand == HoldForHand.NotSaid ? null : counted.Hand.ToString(),
            counted.From == DirectionSource.None ? null : counted.From.ToString());
    }
}
