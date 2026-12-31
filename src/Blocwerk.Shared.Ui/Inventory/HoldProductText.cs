// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Contracts.Documents;

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>How a product's mount types, regions and prices read, on the Server's pages and the offline client's.</summary>
public static class HoldProductText
{
    /// <summary>The regions a price can be said for, as the documents name them.</summary>
    public static readonly IReadOnlyList<(string Value, string Label)> Regions =
        [("Eu", "EU"), ("Switzerland", "Switzerland"), ("UnitedKingdom", "United Kingdom"), ("Usa", "USA")];

    /// <summary>"Screws or bolt", "Screws", "Bolt", or null when nobody said.</summary>
    public static string? Mounts(IReadOnlyList<string>? mounts)
    {
        var screw = mounts?.Contains("Screw") == true;
        var bolt = mounts?.Contains("Bolt") == true;
        return screw && bolt ? "Screws or bolt" : screw ? "Screws" : bolt ? "Bolt" : null;
    }

    /// <summary>"89.00 EUR" for the region, or null without a price there.</summary>
    public static string? Price(IReadOnlyList<HoldsDocumentPrice>? prices, string region) =>
        prices?.FirstOrDefault(p => p.Region == region) is { } p
            ? $"{p.Amount.ToString("0.00", CultureInfo.InvariantCulture)} {p.Currency}"
            : null;
}
