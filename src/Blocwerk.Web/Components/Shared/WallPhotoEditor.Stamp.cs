// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The words of the pipette's row.</summary>
public partial class WallPhotoEditor
{
    /// <summary>The picker's ticks, in the order the design names them: size · colour · material · type · grip type · kickboard.</summary>
    private static readonly (HoldStampProperty Property, string Label)[] StampProperties =
    [
        (HoldStampProperty.Size, "Size"),
        (HoldStampProperty.Color, "Colour"),
        (HoldStampProperty.Material, "Material"),
        (HoldStampProperty.Category, "Type"),
        (HoldStampProperty.HandType, "Grip type"),
        (HoldStampProperty.Kickboard, "Kickboard"),
        (HoldStampProperty.Product, "Product"),
    ];

    private static string StampTitle(HoldStampProperty property) => property switch
    {
        // The one rule worth spelling out on the control itself — see HoldStamp's remarks.
        HoldStampProperty.Color => "Colour. Wood and plastic have separate palettes, so stamping a colour "
            + "the target's material cannot wear brings the sampled material with it.",
        HoldStampProperty.Category => "Hand or foot.",
        HoldStampProperty.HandType => "The grip type (crimp, jug, sloper …).",
        HoldStampProperty.Product => "The hold product (manufacturer and model): stamp it onto every hold of the same set.",
        _ => property.ToString(),
    };

    // The fields a stamp has just set on the hold.
    private static string[] StampedFields(HoldStamp stamp, Hold target)
    {
        var edit = stamp.ToEdit(target);
        (bool Set, string Field)[] fields =
        [
            (stamp.Has(HoldStampProperty.Size), nameof(Hold.Radius)),
            (edit.Color.HasValue, nameof(Hold.Color)),
            (edit.Material.HasValue, nameof(Hold.Material)),
            (edit.HandType.HasValue, nameof(Hold.HandType)),
            (edit.Category.HasValue, nameof(Hold.Category)),
            (edit.IsOnKickboard.HasValue, nameof(Hold.IsOnKickboard)),
            (edit.Product.HasValue, nameof(Hold.HoldProductId)),
        ];
        return [.. fields.Where(f => f.Set).Select(f => f.Field)];
    }

    private static string StampSummary(HoldStamp stamp) =>
        string.Join(", ", StampProperties.Where(p => stamp.Has(p.Property)).Select(p => p.Label.ToLowerInvariant()));
}
