// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.PanelCrop;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Public;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>After every way a centre photo can change, each public view carries the photo as it is now.</summary>
public sealed class PublicPhotoAfterAChangeTests
{
    [Theory]
    [InlineData("crop")]
    [InlineData("crop and undo")]
    [InlineData("confirm")]
    public async Task EveryPublicView_CarriesThePhotoAsItIsNow(string change)
    {
        using var f = new AssetRouteFixture();
        await f.SeedAsync();
        var h = f.Harness;
        var visitor = await GymKit.AccountAsync(h, "visitor");
        var (gymId, _) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);
        await using (var db = h.CreateContext())
        {
            // The wall row and its centre panel start with the same photo, as after an ordinary update.
            var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId);
            wall.IsPublic = true;
            wall.Photo = f.PanelBytes;
            await db.SaveChangesAsync();
        }

        var original = f.Seeded.Panel;
        var replaced = await ChangeAsync(f, change);
        await using var check = h.CreateContext();
        var now = ContentHash.ToHex(await check.WallPanels.Where(p => p.Id == f.Seeded.PanelId).Select(p => p.PhotoSha256).SingleAsync());
        Assert.Equal(change == "crop and undo", now == original);

        var reads = new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On);
        await using var open = reads.CreateDbContext();
        var document = (await PublicDocumentBuilder.WallAsync(open, h.WallId, default))!;
        Assert.Equal(now, document.PhotoSha);
        Assert.Contains(now!, PublicPageMeta.PhotoUrl(document), StringComparison.Ordinal);
        Assert.Equal(now, Assert.Single((await new PublicWallList(reads).PageAsync(0, 20)).Walls).PhotoSha);
        Assert.Equal(now, Assert.Single(await GymKit.ServiceAs(h, visitor).WallsAsync(gymId)).PhotoSha256);
        var guest = new PublicGuestReader(reads, h.RootContextFactory, VisitorContentWorld.Nobody(), Substitute.For<IKioskContext>());
        Assert.Equal(now, (await guest.ReadAsync(h.WallId))!.PhotoSha);

        f.Caller = null;
        Assert.Equal(200, (await f.GetAsync(h.WallId, now!)).Response.StatusCode);
        Assert.Equal(404, (await f.GetAsync(h.WallId, replaced)).Response.StatusCode);
        Assert.Equal(404, (await f.GetAsync(h.WallId, replaced, 640)).Response.StatusCode);
    }

    // Makes the change and returns the hash of the photo it replaced.
    private static async Task<string> ChangeAsync(AssetRouteFixture f, string change)
    {
        var h = f.Harness;
        if (change == "confirm")
        {
            await using (var db = h.CreateContext())
            {
                (await db.WallPanels.SingleAsync(p => p.Id == f.Seeded.PanelId)).StagedPhoto = TestImages.Noise(900, 450, SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
                await db.SaveChangesAsync();
            }

            var panels = new WallPanelService(
                h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);
            await panels.ConfirmPanelAsync(h.WallId, f.Seeded.PanelId, [], []);
            return f.Seeded.Panel;
        }

        var crops = new PanelCropService(h.DbContextFactory, h.CurrentUser, NullLogger<PanelCropService>.Instance);
        await crops.CropAsync(h.WallId, f.Seeded.PanelId, new PanelCropRect(0.1, 0.1, 0.6, 0.6), confirmRemovals: true);
        if (change == "crop")
        {
            return f.Seeded.Panel;
        }

        await using var read = h.CreateContext();
        var cropped = ContentHash.ToHex(await read.WallPanels.Where(p => p.Id == f.Seeded.PanelId).Select(p => p.PhotoSha256).SingleAsync());
        await crops.UndoAsync(h.WallId, f.Seeded.PanelId);
        return cropped!;
    }
}
