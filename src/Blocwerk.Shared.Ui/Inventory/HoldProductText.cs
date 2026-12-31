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
        [("Eu", "EU"), ("Switzerland", "Switzerland"), ("UnitedKingdom", "UK"), ("Usa", "USA")];

    /// <summary>The region as a person says it.</summary>
    public static string RegionName(string region) => Regions.FirstOrDefault(r => r.Value == region).Label ?? region;

    /// <summary>"Screws or bolt", "Screws", "Bolt", or null when nobody said.</summary>
    public static string? Mounts(IReadOnlyList<string>? mounts)
    {
        var screw = mounts?.Contains("Screw") == true;
        var bolt = mounts?.Contains("Bolt") == true;
        return screw && bolt ? "Screws or bolt" : screw ? "Screws" : bolt ? "Bolt" : null;
    }

    /// <summary>The price for the region ("89 €"), or null without a price there.</summary>
    public static string? Price(IReadOnlyList<HoldsDocumentPrice>? prices, string region) =>
        prices?.FirstOrDefault(p => p.Region == region) is { } p ? Money(p.Amount, p.Currency) : null;

    /// <summary>"89 €", "CHF 95", "£80", "$99"; cents only where there are some.</summary>
    public static string Money(decimal amount, string currency)
    {
        var number = amount.ToString(amount == decimal.Truncate(amount) ? "0" : "0.00", CultureInfo.InvariantCulture);
        return currency switch
        {
            "EUR" => $"{number} €",
            "GBP" => $"£{number}",
            "USD" => $"${number}",
            _ => $"{currency} {number}",
        };
    }

    /// <summary>A link only when it is an http or https address.</summary>
    public static string? SafeLink(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? url
            : null;

    /// <summary>Where a link goes, short: the host always, the end of a long path.</summary>
    public static string ShortLink(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host.Length == 0)
        {
            return url;
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.Length <= 24)
        {
            return uri.Host + path;
        }

        var last = path[(path.LastIndexOf('/') + 1)..];
        return $"{uri.Host}/…/{(last.Length > 20 ? last[^20..] : last)}";
    }
}
