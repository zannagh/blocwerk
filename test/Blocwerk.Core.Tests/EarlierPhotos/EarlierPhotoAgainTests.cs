// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.PanelCrop;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.EarlierPhotos;

/// <summary>
/// The very same photo is uploaded again after its removal, there or on another wall, and cropped. The change history had a
/// copy of it before, so "Undo crop" must not find the removal's grey picture under its hash.
/// </summary>
public class EarlierPhotoAgainTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task UndoCrop_BringsTheRealPhotoBack(bool sameWall) => AgainAsync(sameWall, null);

    [PostgresFact]
    [Trait("Db", "Postgres")]
    public Task UndoCrop_BringsTheRealPhotoBack_OnPostgres() => AgainAsync(sameWall: false, PostgresTestDatabase.Create());

    private static async Task AgainAsync(bool sameWall, PostgresTestDatabase? postgres)
    {
        using var f = new PanelCropFixture(postgres);
        await f.SeedAsync();
        var h = f.Harness;
        await ShowAsync(f, TestImages.Noise(400, 300));
        var (wall, earlier) = await EarlierAsync(f, sameWall);

        await Service(h).RemoveAsync(wall, EarlierPhotoKind.Panel, earlier);
        await using (var db = h.CreateContext())
        {
            Assert.DoesNotContain(await db.JournalBlobs.ToListAsync(), b => b.Sha256 == EarlierPhotoKit.Hex(f.OriginalPhoto));
        }

        await ShowAsync(f, f.OriginalPhoto);
        var journal = new ChangeJournal();
        var factory = new JournallingDbContextFactory(h.DbContextFactory.ConnectionString, journal);
        var crops = new PanelCropService(
            factory, h.CurrentUser, NullLogger<PanelCropService>.Instance,
            changeJournal: journal, refinementQueue: f.Queue, reverter: new ChangeJournalReverter(factory, journal));
        await crops.CropAsync(h.WallId, f.PanelId, new PanelCropRect(0.1, 0.1, 0.8, 0.8), confirmRemovals: true);

        Assert.True((await crops.UndoAsync(h.WallId, f.PanelId)).RevertedFromJournal);

        Assert.Equal(f.OriginalPhoto, (await f.LoadPanelAsync()).Photo);
    }

    /// <summary>The fixture's photo as an earlier one of its wall or of another, with a copy in the change history.</summary>
    private static async Task<(Guid Wall, Guid Panel)> EarlierAsync(PanelCropFixture f, bool sameWall)
    {
        var h = f.Harness;
        var sha = EarlierPhotoKit.Hex(f.OriginalPhoto);
        await using var db = h.CreateContext();
        var wall = h.WallId;
        if (!sameWall)
        {
            var other = new Wall { Name = "First", OwnerId = h.Owner.Id, CurrentGeneration = 0 };
            db.Walls.Add(other);
            db.WallMembers.Add(new WallMember { WallId = other.Id, UserId = h.Owner.Id, Role = WallRole.Admin });
            db.WallPanels.Add(new WallPanel { WallId = other.Id, Generation = 0, Photo = TestImages.Noise(90, 70), PhotoContentType = "image/jpeg" });
            wall = other.Id;
        }

        var panel = new WallPanel { WallId = wall, Generation = -1, Photo = f.OriginalPhoto, PhotoContentType = "image/jpeg" };
        var batch = new ChangeJournalBatch { Label = "adhoc" };
        db.WallPanels.Add(panel);
        db.ChangeJournalBatches.Add(batch);
        db.JournalBlobs.Add(new JournalBlob { Sha256 = sha, Bytes = f.OriginalPhoto, Len = f.OriginalPhoto.Length });
        db.ChangeJournalEntries.Add(new ChangeJournalEntry
        {
            BatchId = batch.Id, EntityType = nameof(WallPanel), KeyJson = $"{{\"Id\":\"{panel.Id}\"}}", Op = ChangeJournalOp.Insert,
            AfterJson = $"{{\"Photo\":{{\"$blob\":\"{sha}\",\"len\":{f.OriginalPhoto.Length}}}}}",
        });
        await db.SaveChangesAsync();
        return (wall, panel.Id);
    }

    private static async Task ShowAsync(PanelCropFixture f, byte[] photo)
    {
        await using var db = f.Harness.CreateContext();
        (await db.WallPanels.SingleAsync(p => p.Id == f.PanelId)).Photo = photo;
        await db.SaveChangesAsync();
    }

    private static EarlierPhotoService Service(WallTestHarness h) => new(
        h.DbContextFactory,
        h.CurrentUser,
        Substitute.For<ICaptureFileStore>(),
        new RemovedPhotoFiles(h.RootContextFactory, Substitute.For<IImageVariantEraser>()),
        new GalleryCopies(Substitute.For<IWallImageStorage>()),
        NullLogger<EarlierPhotoService>.Instance);
}
