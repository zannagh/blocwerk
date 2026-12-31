// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using SkiaSharp;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// A wall of hold products per engine (hold-products.spec.mjs writes to it): a set of four with three on the wall, a
/// single hold that only takes a bolt, two holds without a product, and a change the wall made that waits for an admin.
/// </summary>
internal static class SeedHoldProducts
{
    public static void Add(BlocwerkDbContext db, Wall wall, WallPanel panel, Guid ownerId, string engine)
    {
        // The editor shows the holds of the wall's version only.
        wall.CurrentGeneration = panel.Generation;
        var (wallId, panelId) = (wall.Id, panel.Id);
        var maker = new HoldManufacturer { Name = $"Kieselform {engine}", Approval = HoldApproval.Approved };
        var names = new[] { "1/4", "2/4", "3/4", "4/4" };
        var set = names.Select(n => new HoldSetMember(Guid.NewGuid(), n)).ToList();
        var crimp = Product(maker, "Technical Crimp", SKColors.OrangeRed, HoldMounts.Screw | HoldMounts.Bolt);
        crimp.SetMembers = set;
        crimp.Prices = [new HoldPrice(HoldPriceRegion.Eu, 89m, "EUR"), new HoldPrice(HoldPriceRegion.Switzerland, 95m, "CHF")];
        var sloper = Product(maker, "Sloper M", SKColors.SteelBlue, HoldMounts.Bolt);
        sloper.Prices = [new HoldPrice(HoldPriceRegion.Eu, 34m, "EUR")];
        db.AddRange(maker, crimp, sloper);

        for (var i = 0; i < 6; i++)
        {
            var hold = new Hold { WallId = wallId, WallPanelId = panelId, Generation = panel.Generation, X = 0.15 + (i * 0.14), Y = 0.5, Radius = 0.045 };
            (hold.HoldProductId, hold.SetMemberId) = i switch
            {
                < 2 => (crimp.Id, set[i].Id),
                2 => (crimp.Id, set[3].Id),
                3 => ((Guid?)sloper.Id, (Guid?)null),
                _ => (null, null),
            };
            db.Holds.Add(hold);
        }

        db.WallHoldProducts.Add(new WallHoldProduct
        {
            WallId = wallId, ProductId = crimp.Id, InQueue = true, ChangedByUserId = ownerId,
            Changed = WallProductFields.BuyUrl | WallProductFields.Prices,
            BuyUrl = "https://kieselform.example/crimps/set-of-four",
            Prices = [new HoldPrice(HoldPriceRegion.Eu, 94m, "EUR")],
        });
    }

    private static HoldProduct Product(HoldManufacturer maker, string name, SKColor colour, HoldMounts mounts)
    {
        using var bitmap = new SKBitmap(128, 128);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            using var paint = new SKPaint { Color = colour, IsAntialias = true };
            canvas.DrawOval(64, 70, 56, 38, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        var picture = image.Encode(SKEncodedImageFormat.Webp, 90).ToArray();
        return new HoldProduct
        {
            ManufacturerId = maker.Id, Name = name, Approval = HoldApproval.Approved, Mounts = mounts,
            BuyUrl = "https://kieselform.example/" + name.ToLowerInvariant().Replace(' ', '-'),
            Image = picture, ImageContentType = "image/webp", ImageSha256 = System.Security.Cryptography.SHA256.HashData(picture),
        };
    }
}
