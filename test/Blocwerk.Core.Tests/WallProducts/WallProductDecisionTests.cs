// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.WallUndo;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>What an app admin decides about, what undo puts back, and what a change of the shared product leaves of walls' own.</summary>
public sealed class WallProductDecisionTests
{
    [Theory]
    [InlineData(HoldApproval.Waiting)]
    [InlineData(HoldApproval.Rejected)]
    public async Task AProductNobodyElseSees_TakesNothingOver(HoldApproval approval)
    {
        using var s = await WallProductScene.CreateAsync();
        var version = (await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"))).OwnVersion!.Value;
        await AdminAsync(s, p => p.Approval = approval);

        await Assert.ThrowsAsync<UserFacingException>(() => WallProductQueueTests.Admin(s).TakeOverAsync(s.H.WallId, s.ProductId, version));

        Assert.NotNull(await s.VersionAsync(s.H.WallId));
    }

    [Fact]
    public async Task AnOlderProposal_DoesNotBringBackWhatWasTakenOver()
    {
        using var s = await WallProductScene.CreateAsync();
        await AdminAsync(s, p =>
        {
            p.OpenProposal();
            (p.ProposedName, p.ProposedBuyUrl) = ("Better crimp", "https://old.example/");
        });
        var version = (await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"))).OwnVersion!.Value;

        await WallProductQueueTests.Admin(s).TakeOverAsync(s.H.WallId, s.ProductId, version);

        await using var db = s.H.DbContextFactory.CreateDbContext();
        var product = await db.HoldProducts.SingleAsync();
        Assert.Equal(("Better crimp", "https://ours.example/"), (product.ProposedName, product.ProposedBuyUrl));
    }

    [Fact]
    public async Task AnAdminOutsideAPrivateWall_SeesAQueuedPicture_AndNothingElseOfIt()
    {
        using var s = await WallProductScene.CreateAsync();
        var sha = (await s.ChangeAsync(s.H.WallId, Picture(SKColors.Red))).WallImageSha!;
        var admin = new User { Identifier = "admin", DisplayName = "admin" };
        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            db.Users.Add(admin);
            await db.SaveChangesAsync();
        }

        await HoldProductServiceTests.MakeAppAdminAsync(s.H, admin);
        s.H.ActingUser = admin;

        Assert.NotNull(await s.Walls().PictureAsync(s.H.WallId, s.ProductId, sha, null));
        Assert.Null(await s.Walls().GetAsync(s.H.WallId, s.ProductId));

        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            db.CurrentUserId = Guid.Empty;
            (await db.WallHoldProducts.SingleAsync()).InQueue = false;
            await db.SaveChangesAsync();
        }

        Assert.Null(await s.Walls().PictureAsync(s.H.WallId, s.ProductId, sha, null));
    }

    [Fact]
    public void AWallUpdatesPrint_HoldsNoSetMemberId()
    {
        var hold = new Hold { X = 0.3, Y = 0.4, Radius = 0.02, SetMemberId = A };
        var print = WallStateReader.Print(hold);

        hold.SetMemberId = B;

        Assert.Equal(print, WallStateReader.Print(hold));
    }

    [Fact]
    public async Task AHoldWrittenBackAsBeforeAMerge_GetsTheKeptSetsName()
    {
        using var s = await WallProductScene.CreateAsync();
        var (into, a) = await WallProductMergeTests.OtherProductAsync(s, "A", "B");
        await WallProductQueueTests.Admin(s).MergeProductsAsync(s.ProductId, into);

        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            db.CurrentUserId = Guid.Empty;
            var hold = await db.Holds.SingleAsync(h => h.Id == s.Holds[0].Id);
            (hold.HoldProductId, hold.SetMemberId) = (s.ProductId, A);

            // What a journal revert runs before it saves the hold as it was.
            await HoldProductQueries.ResolveTrackedHoldsAsync(db, CancellationToken.None);
            await db.SaveChangesAsync();
        }

        var stored = await s.HoldAsync(s.Holds[0].Id);
        Assert.Equal((into, a), (stored.HoldProductId, stored.SetMemberId));
    }

    [Fact]
    public async Task ASharedChangeToWhatAWallHas_EndsTheWallsOwn()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"));
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);

        await HoldProductServiceTests.Service(s.H).UpdateAsync(s.ProductId, "Crimp", "https://ours.example/");

        Assert.Null(await s.VersionAsync(s.H.WallId));
    }

    [Fact]
    public async Task TheQueueList_CarriesTheChange_WithoutReadingPictures()
    {
        using var s = await WallProductScene.CreateAsync();
        var sha = (await s.ChangeAsync(s.H.WallId, Picture(SKColors.Red))).WallImageSha;
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);

        var change = Assert.Single(await WallProductQueueTests.Admin(s).WallChangesAsync());

        Assert.Equal((sha, WallProductFields.Image), (change.Wall.WallImageSha, change.Changed));
    }

    [Fact]
    public async Task AnUploadedPicture_IsStoredUpright_WithoutWhatTheCameraWrote()
    {
        using var s = await WallProductScene.CreateAsync();
        var tagged = TurnedWithPlaceData();

        await s.ChangeAsync(s.H.WallId, new WallProductEdit { Image = FieldUpdate<byte[]?>.Set(tagged) });
        await using var db = s.H.DbContextFactory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;
        var own = await db.WallHoldProducts.AsNoTracking().Select(o => o.Image).SingleAsync();

        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);
        await HoldProductServiceTests.Service(s.H).SetImageAsync(s.ProductId, tagged);
        var shared = (await db.HoldProducts.AsNoTracking().SingleAsync()).Image;

        foreach (var stored in new[] { own!, shared! })
        {
            Assert.DoesNotContain("GPSLatitude", System.Text.Encoding.ASCII.GetString(stored));
            using var picture = SKBitmap.Decode(stored);
            Assert.Equal((8, 16), (picture.Width, picture.Height));
        }
    }

    // A wide JPEG whose EXIF says "turn a quarter" (orientation 6), with a place written behind the tag.
    private static byte[] TurnedWithPlaceData()
    {
        using var bitmap = new SKBitmap(16, 8);
        bitmap.Erase(SKColors.Green);
        using var image = SKImage.FromBitmap(bitmap);
        var plain = image.Encode(SKEncodedImageFormat.Jpeg, 80).ToArray();
        byte[] exif =
        [
            .. "Exif\0\0"u8, .. "MM"u8, 0, 42, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0,
            .. "GPSLatitude=47.0"u8,
        ];
        return [.. plain[..2], 0xFF, 0xE1, 0, (byte)(exif.Length + 2), .. exif, .. plain[2..]];
    }

    [Fact]
    public async Task AWallsVersion_FollowsThroughAChainOfMerges()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"));
        var (second, _) = await WallProductMergeTests.OtherProductAsync(s, "A", "B");
        await WallProductQueueTests.Admin(s).MergeProductsAsync(s.ProductId, second);
        var third = (await HoldProductServiceTests.Service(s.H).EnsureAsync(s.H.WallId, "Euro Holds", "Crimp 3")).Id;
        await AdminAsync(s, p => p.Approval = HoldApproval.Approved, third);

        await WallProductQueueTests.Admin(s).MergeProductsAsync(second, third);

        Assert.Equal("https://ours.example/", (await s.Walls().GetAsync(s.H.WallId, s.ProductId))!.BuyUrl);
        Assert.Equal(third, (await s.HoldAsync(s.Holds[0].Id)).HoldProductId);
        Assert.NotNull((await s.HoldAsync(s.Holds[0].Id)).SetMemberId);
    }

    [Fact]
    public async Task ASave_ClearsSetNameAndMount()
    {
        using var s = await WallProductScene.CreateAsync();
        var hold = (await s.HoldAsync(s.Holds[0].Id)).Clone();
        hold.Mount = HoldMounts.Bolt;
        var saver = new HoldBatchSaver(s.H.WallService, _ => Task.FromResult(Guid.Empty), NullLogger.Instance);
        await saver.SaveAsync(new([], [hold], [], []));
        var before = hold.Clone();
        (hold.SetMemberId, hold.Mount) = (null, null);

        await saver.SaveAsync(new([], [hold], [], []) { Before = new Dictionary<Guid, Hold> { [hold.Id] = before } });

        var stored = await s.HoldAsync(hold.Id);
        Assert.Equal((null, null), (stored.SetMemberId, stored.Mount));
    }

    private static WallProductEdit Picture(SKColor color) =>
        new() { Image = FieldUpdate<byte[]?>.Set(WallProductScene.Picture(color)) };

    private static async Task AdminAsync(WallProductScene s, Action<HoldProduct> change, Guid? productId = null)
    {
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);
        await using var db = s.H.DbContextFactory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;
        var id = productId ?? s.ProductId;
        change(await db.HoldProducts.SingleAsync(p => p.Id == id));
        await db.SaveChangesAsync();
    }
}
