// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>A wall's picture of a product is read under the wall's rights, at an address that changes with it.</summary>
public sealed class WallProductPictureTests
{
    [Fact]
    public async Task ItNeedsTheWall_AMember_OrTheShareLink_NotAStranger()
    {
        using var s = await WallProductScene.CreateAsync();
        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            db.CurrentUserId = Guid.Empty;
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == s.H.WallId).ExecuteUpdateAsync(x => x.SetProperty(w => w.ShareToken, "share-me"));
        }

        var sha = (await SetPictureAsync(s, SKColors.Red)).WallImageSha!;
        Assert.NotNull(await s.Walls().PictureAsync(s.H.WallId, s.ProductId, sha, null));

        s.H.ActingUser = new Entities.User { Identifier = "stranger", DisplayName = "stranger" };
        Assert.Null(await s.Walls().PictureAsync(s.H.WallId, s.ProductId, sha, null));
        Assert.Null(await s.Walls().PictureAsync(s.H.WallId, s.ProductId, sha, "wrong"));
        Assert.NotNull(await s.Walls().PictureAsync(s.H.WallId, s.ProductId, sha, "share-me"));
    }

    [Fact]
    public async Task ItsAddressChangesWithThePicture_AndNoOtherWallAnswersIt()
    {
        using var s = await WallProductScene.CreateAsync();
        var first = (await SetPictureAsync(s, SKColors.Red)).WallImageSha!;
        var second = (await SetPictureAsync(s, SKColors.Blue)).WallImageSha!;

        Assert.NotEqual(first, second);
        Assert.Null(await s.Walls().PictureAsync(s.H.WallId, s.ProductId, first, null));
        var picture = await s.Walls().PictureAsync(s.H.WallId, s.ProductId, second, null);
        Assert.Equal(HoldProductImage.Clean(Picture(SKColors.Blue)).Image, await HoldProductServiceTests.Service(s.H).PictureBytesAsync(picture!));
        Assert.Null(await s.Walls().PictureAsync(s.OtherWallId, s.ProductId, second, null));
        Assert.Null((await s.SeenOnAsync(s.OtherWallId)).WallImageSha);
    }

    [Fact]
    public void TheUploadEncoder_DropsLocationData()
    {
        var plain = Picture(SKColors.Green);
        var exif = Encoding.ASCII.GetBytes("Exif\0\0GPSLatitude=47.0");
        byte[] tagged = [.. plain[..2], 0xFF, 0xE1, 0, (byte)(exif.Length + 2), .. exif, .. plain[2..]];

        var stored = AvatarImageEncoder.Scale(tagged).Image;

        Assert.DoesNotContain("GPSLatitude", Encoding.ASCII.GetString(stored));
        Assert.StartsWith("image/", HoldProductImage.Check(stored));
    }

    private static Task<HoldProductView> SetPictureAsync(WallProductScene s, SKColor color) =>
        s.ChangeAsync(s.H.WallId, new WallProductEdit { Image = FieldUpdate<byte[]?>.Set(Picture(color)) });
}
