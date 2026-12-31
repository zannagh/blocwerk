// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Shared.Ui.Inventory;

namespace Blocwerk.Web.Components.Shared.HoldProducts;

/// <summary>The product form's fields, and what of them differs from the product as it was read.</summary>
public sealed partial class ProductDraft
{
    private const int MaxTyped = 101;

    private string seededNames = string.Empty;

    private ProductDraft(HoldProductView loaded)
    {
        Loaded = loaded;
    }

    public HoldProductView Loaded { get; }

    public string Name { get; set; } = string.Empty;

    public Guid ManufacturerId { get; set; }

    public string BuyUrl { get; set; } = string.Empty;

    public bool Screw { get; set; }

    public bool Bolt { get; set; }

    public bool IsSet { get; set; }

    public int Count { get; set; } = 2;

    public SetNaming Naming { get; set; }

    public string OwnNames { get; set; } = string.Empty;

    public List<PriceRow> Prices { get; } = [];

    /// <summary>A newly uploaded picture, already scaled.</summary>
    public byte[]? NewPicture { get; private set; }

    public bool PictureRemoved { get; private set; }

    public HoldMounts Mounts => (Screw ? HoldMounts.Screw : HoldMounts.None) | (Bolt ? HoldMounts.Bolt : HoldMounts.None);

    public IReadOnlyList<string> SetNames => IsSet ? ProductSetNames.Of(Naming, Math.Clamp(Count, 0, MaxTyped), OwnNames) : [];

    /// <summary>True when something was typed that saving would send, or could not send.</summary>
    public bool IsDirty
    {
        get
        {
            try
            {
                var edit = ToWallEdit();
                return edit.Name.HasValue || edit.BuyUrl.HasValue || edit.Image.HasValue || edit.Mounts.HasValue
                    || edit.SetMembers.HasValue || edit.Prices.HasValue || ManufacturerId != Loaded.ManufacturerId;
            }
            catch (UserFacingException)
            {
                return true;
            }
        }
    }

    public static ProductDraft From(HoldProductView view)
    {
        var names = view.SetMembers.Select(m => m.Name).ToList();
        var draft = new ProductDraft(view)
        {
            Name = view.Name,
            ManufacturerId = view.ManufacturerId,
            BuyUrl = view.BuyUrl ?? string.Empty,
            Screw = view.Mounts.HasFlag(HoldMounts.Screw),
            Bolt = view.Mounts.HasFlag(HoldMounts.Bolt),
            IsSet = names.Count > 0,
            Count = names.Count > 0 ? names.Count : 2,
            Naming = names.Count > 0 ? ProductSetNames.NamingOf(names) : SetNaming.Numbers,
            OwnNames = string.Join('\n', names),
        };
        draft.seededNames = draft.OwnNames;
        draft.Prices.AddRange(view.Prices.Select(p => new PriceRow
        {
            Region = p.Region,
            Amount = p.Amount.ToString(p.Amount == decimal.Truncate(p.Amount) ? "0" : "0.00", CultureInfo.InvariantCulture),
            Currency = p.Currency,
        }));
        return draft;
    }

    /// <summary>
    /// Changes how the holds are named. Own names start from the ones shown, so a name can be changed rather than all
    /// typed; names the product already has of its own, and names typed here, are kept.
    /// </summary>
    public void UseNaming(SetNaming naming)
    {
        var untouched = OwnNames == seededNames;
        var had = Loaded.SetMembers.Count > 0 && ProductSetNames.NamingOf([.. Loaded.SetMembers.Select(m => m.Name)]) == SetNaming.Own;
        if (naming == SetNaming.Own && Naming != SetNaming.Own && untouched && !had)
        {
            OwnNames = seededNames = string.Join('\n', SetNames);
        }

        Naming = naming;
    }

    public void SetPicture(byte[] scaled) => (NewPicture, PictureRemoved) = (scaled, false);

    public void RemovePicture() => (NewPicture, PictureRemoved) = (null, true);

    public void AddPrice()
    {
        var free = Enum.GetValues<HoldPriceRegion>().Except(Prices.Select(p => p.Region)).ToList();
        if (free.Count > 0)
        {
            Prices.Add(new PriceRow { Region = free[0] });
        }
    }

    /// <summary>The change for a wall: only what differs from what was read.</summary>
    public WallProductEdit ToWallEdit()
    {
        var name = Name.Trim();
        var url = Blank(BuyUrl);
        return new WallProductEdit
        {
            Name = name == Loaded.Name ? FieldUpdate<string>.Keep : FieldUpdate<string>.Set(name),
            BuyUrl = url == Loaded.BuyUrl ? FieldUpdate<string?>.Keep : FieldUpdate<string?>.Set(url),
            Image = NewPicture is null && !PictureRemoved ? FieldUpdate<byte[]?>.Keep : FieldUpdate<byte[]?>.Set(NewPicture),
            Mounts = ChangedMounts(),
            SetMembers = ChangedSet(),
            Prices = ChangedPrices(),
        };
    }

    /// <summary>The same for the shared product, its maker included, on the version that was read.</summary>
    public SharedProductEdit ToSharedEdit()
    {
        var wall = ToWallEdit();
        return new SharedProductEdit
        {
            Read = SharedProductVersion.Of(Loaded),
            Name = wall.Name,
            BuyUrl = wall.BuyUrl,
            Image = wall.Image,
            Mounts = wall.Mounts,
            SetMembers = wall.SetMembers,
            Prices = wall.Prices,
            ManufacturerId = ManufacturerId == Loaded.ManufacturerId ? FieldUpdate<Guid>.Keep : FieldUpdate<Guid>.Set(ManufacturerId),
        };
    }

    private static string? Blank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private FieldUpdate<HoldMounts> ChangedMounts() =>
        Mounts == Loaded.Mounts ? FieldUpdate<HoldMounts>.Keep : FieldUpdate<HoldMounts>.Set(Mounts);

    private FieldUpdate<IReadOnlyList<HoldSetMember>?> ChangedSet()
    {
        var names = SetNames;
        EnsureSetAsTyped();
        return names.SequenceEqual(Loaded.SetMembers.Select(m => m.Name))
            ? FieldUpdate<IReadOnlyList<HoldSetMember>?>.Keep
            : FieldUpdate<IReadOnlyList<HoldSetMember>?>.Set(ProductSetNames.Members(Loaded.SetMembers, Naming, names));
    }

    // Refused rather than quietly made into something else. A set that was read with one hold stays as it is.
    private void EnsureSetAsTyped()
    {
        if (!IsSet)
        {
            return;
        }

        if (Naming == SetNaming.Own)
        {
            var names = SetNames;
            if (names.Count < 2 && !(Loaded.SetMembers.Count > 0 && names.SequenceEqual(Loaded.SetMembers.Select(m => m.Name))))
            {
                throw new UserFacingException("Name at least two, or untick 'A set'.");
            }

            return;
        }

        if (Count < 2 && Count != Loaded.SetMembers.Count)
        {
            throw new UserFacingException("A set has at least two holds. Untick 'A set' for a single hold.");
        }

        if (Naming == SetNaming.Letters && Count > ProductSetNames.MaxLetters)
        {
            throw new UserFacingException($"With letters a set can have at most {ProductSetNames.MaxLetters} holds. Use numbers or own names.");
        }
    }

    private FieldUpdate<IReadOnlyList<HoldPrice>?> ChangedPrices()
    {
        // A price goes away with its row's own button, never by a field that was emptied.
        if (Prices.FirstOrDefault(p => string.IsNullOrWhiteSpace(p.Amount)) is { } empty)
        {
            throw new UserFacingException($"Enter the price for {HoldProductText.RegionName(empty.Region.ToString())}, or remove that row with ×.");
        }

        var prices = Prices.Select(Parse).ToList();
        return prices.OrderBy(p => p.Region).SequenceEqual(Loaded.Prices.OrderBy(p => p.Region))
            ? FieldUpdate<IReadOnlyList<HoldPrice>?>.Keep
            : FieldUpdate<IReadOnlyList<HoldPrice>?>.Set(prices);
    }

    private static HoldPrice Parse(PriceRow row) => new(row.Region, TypedAmount.Parse(row.Amount), row.Currency);
}
