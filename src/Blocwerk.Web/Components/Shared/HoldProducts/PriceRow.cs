// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared.HoldProducts;

/// <summary>One price as it is being typed.</summary>
public sealed class PriceRow
{
    private HoldPriceRegion region;

    /// <summary>The region; the currency follows it until it is picked otherwise.</summary>
    public HoldPriceRegion Region
    {
        get => region;
        set
        {
            region = value;
            Currency = Usual(value);
        }
    }

    public string Amount { get; set; } = string.Empty;

    public string Currency { get; set; } = "EUR";

    public static string Usual(HoldPriceRegion region) => region switch
    {
        HoldPriceRegion.Switzerland => "CHF",
        HoldPriceRegion.UnitedKingdom => "GBP",
        HoldPriceRegion.Usa => "USD",
        _ => "EUR",
    };
}
