// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The words of the pipette's row.</summary>
public partial class WallPhotoEditor
{
    /// <summary>The picker's ticks, in the order the design names them: size · colour · material · type · sub-type · kickboard.</summary>
    private static readonly (HoldStampProperty Property, string Label)[] StampProperties =
    [
        (HoldStampProperty.Size, "Size"),
        (HoldStampProperty.Color, "Colour"),
        (HoldStampProperty.Material, "Material"),
        (HoldStampProperty.Category, "Type"),
        (HoldStampProperty.HandType, "Sub-type"),
        (HoldStampProperty.Kickboard, "Kickboard"),
        (HoldStampProperty.Product, "Product"),
    ];

    private static string StampTitle(HoldStampProperty property) => property switch
    {
        // The one rule worth spelling out on the control itself — see HoldStamp's remarks.
        HoldStampProperty.Color => "Colour. Wood and plastic have separate palettes, so stamping a colour "
            + "the target's material cannot wear brings the sampled material with it.",
        HoldStampProperty.Category => "Hand or foot.",
        HoldStampProperty.HandType => "The hand sub-type (crimp, jug, sloper …).",
        HoldStampProperty.Product => "The hold product (manufacturer and model): stamp it onto every hold of the same set.",
        _ => property.ToString(),
    };

    private static string StampSummary(HoldStamp stamp) =>
        string.Join(", ", StampProperties.Where(p => stamp.Has(p.Property)).Select(p => p.Label.ToLowerInvariant()));
}
