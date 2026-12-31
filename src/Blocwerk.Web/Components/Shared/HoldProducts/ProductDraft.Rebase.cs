// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Shared.Ui.Inventory;

namespace Blocwerk.Web.Components.Shared.HoldProducts;

/// <summary>Somebody else saved in the meantime: what was typed is kept, on top of what is there now.</summary>
public sealed partial class ProductDraft
{
    /// <summary>A draft of <paramref name="now"/> with every field that was changed here still as it was typed.</summary>
    public ProductDraft Onto(HoldProductView now)
    {
        var read = From(Loaded);
        var mine = From(now);
        if (Name != read.Name)
        {
            mine.Name = Name;
        }

        if (BuyUrl != read.BuyUrl)
        {
            mine.BuyUrl = BuyUrl;
        }

        if (ManufacturerId != read.ManufacturerId)
        {
            mine.ManufacturerId = ManufacturerId;
        }

        if (Mounts != read.Mounts)
        {
            (mine.Screw, mine.Bolt) = (Screw, Bolt);
        }

        if ((IsSet, Count, Naming, OwnNames) != (read.IsSet, read.Count, read.Naming, read.OwnNames))
        {
            (mine.IsSet, mine.Count, mine.Naming, mine.OwnNames) = (IsSet, Count, Naming, OwnNames);
        }

        if (!Rows(Prices).SequenceEqual(Rows(read.Prices)))
        {
            mine.Prices.Clear();
            mine.Prices.AddRange(Prices);
        }

        (mine.NewPicture, mine.PictureRemoved) = (NewPicture, PictureRemoved);
        return mine;
    }

    /// <summary>What differs between the product as it was read and <paramref name="now"/>, in words.</summary>
    public IReadOnlyList<string> ChangedSince(HoldProductView now)
    {
        var said = new List<string>();
        if (now.Name != Loaded.Name)
        {
            said.Add($"the name is now '{now.Name}'");
        }

        if (now.BuyUrl != Loaded.BuyUrl)
        {
            said.Add(now.BuyUrl is null ? "the buy link was removed" : $"the buy link is now {now.BuyUrl}");
        }

        if (now.ManufacturerId != Loaded.ManufacturerId)
        {
            said.Add($"the manufacturer is now {now.Manufacturer}");
        }

        if (now.Mounts != Loaded.Mounts)
        {
            said.Add("the ways to mount it changed");
        }

        if (!now.SetMembers.Select(m => m.Name).SequenceEqual(Loaded.SetMembers.Select(m => m.Name)))
        {
            said.Add(now.SetMembers.Count == 0 ? "it is no longer a set" : $"the set is now {string.Join(", ", now.SetMembers.Select(m => m.Name))}");
        }

        if (!now.Prices.OrderBy(p => p.Region).SequenceEqual(Loaded.Prices.OrderBy(p => p.Region)))
        {
            said.Add("the prices are now " + (now.Prices.Count == 0
                ? "none"
                : string.Join(", ", now.Prices.Select(p => $"{HoldProductText.RegionName(p.Region.ToString())} {HoldProductText.Money(p.Amount, p.Currency)}"))));
        }

        if (now.ImageSha != Loaded.ImageSha)
        {
            said.Add("the picture changed");
        }

        return said;
    }

    private static IEnumerable<(Core.Entities.HoldPriceRegion, string, string)> Rows(IEnumerable<PriceRow> rows) =>
        rows.Select(r => (r.Region, r.Amount, r.Currency));
}
