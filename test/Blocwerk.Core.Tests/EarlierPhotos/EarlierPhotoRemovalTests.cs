// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Migrations;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using SkiaSharp;

namespace Blocwerk.Core.Tests.EarlierPhotos;

/// <summary>An earlier photo that is removed is gone from every place the server keeps one, and nothing else is.</summary>
public class EarlierPhotoRemovalTests
{
    [Fact]
    public Task EveryCopyGoes_AndNothingElse() => EveryCopyGoesAsync(null);

    [PostgresFact]
    [Trait("Db", "Postgres")]
    public Task EveryCopyGoes_AndNothingElse_OnPostgres() => EveryCopyGoesAsync(PostgresTestDatabase.Create());

    [Fact]
    public async Task TheGreyPicture_HasTheSizeAndTheTurnOfThePhoto_SoHoldsStayInPlace()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();

        await k.RemoveAsync();

        await using var db = k.H.CreateContext();
        var panel = await db.WallPanels.SingleAsync(p => p.Id == k.OldPanel);
        AssertGreyLike(k.Shown, panel.Photo!);
        AssertGreyLike(k.Original, await db.WallPanelCrops.Select(c => c.OriginalPhoto).SingleAsync());
        Assert.Equal(1, panel.PhotoRevision);
        Assert.Equal(ContentHash.Of(panel.Photo), panel.PhotoSha256);
        Assert.NotNull(panel.PhotoRemovedAt);
    }

    [Fact]
    public async Task TheOldVersion_KeepsItsOwnPanel_AndDoesNotFallBackToAnOlderPhoto()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        await k.ChangeAsync(db =>
        {
            db.WallPanels.Add(new Core.Entities.WallPanel { WallId = k.H.WallId, Generation = 1, Photo = TestImages.Noise(50, 40) });
            return Task.CompletedTask;
        });

        await k.RemoveAsync();

        await using var db = k.H.CreateContext();
        var then = await db.WallPanels.Where(p => p.WallId == k.H.WallId && p.Col == 0 && p.Photo != null && p.Generation <= 2)
            .OrderByDescending(p => p.Generation).FirstAsync();
        Assert.Equal(k.OldPanel, then.Id);
    }

    [Fact]
    public async Task AnotherEarlierPhoto_ThatOnceStoodInItsRow_KeepsEveryCopy()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        await k.AlsoShowFirstCutAsync();
        var sha = EarlierPhotoKit.Hex(k.FirstCut);
        var before = (await k.EverythingAsync()).Where(f => f.Sha == sha).Select(f => f.Place).Order().ToList();
        Assert.Equal(3, before.Count);

        await k.RemoveAsync();

        Assert.Equal(before, (await k.EverythingAsync()).Where(f => f.Sha == sha).Select(f => f.Place).Order());
        await using var db = k.H.CreateContext();
        Assert.Contains(await db.WallCapturePhotos.ToListAsync(), p => p.ContentHash == sha);
        Assert.Contains(await db.WallScanZooms.ToListAsync(), z => ContentHash.ToHex(z.PhotoSha256) == sha);
        Assert.DoesNotContain(await db.WallRemovedPhotos.ToListAsync(), p => ContentHash.ToHex(p.PhotoSha256) == sha);
        Assert.DoesNotContain(await k.EverythingAsync(), f => f.Sha == EarlierPhotoKit.Hex(k.Shown) || f.Sha == EarlierPhotoKit.Hex(k.Original));
    }

    [Fact]
    public async Task TheSameFileInTheGallery_GoesToo_AndOtherUploadsStay()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        await k.UploadAsync(k.Shown);
        var old = await k.UploadAsync(k.Original, hashed: false);
        var scaled = Directory.CreateDirectory(Path.Combine(k.StorageRoot, "variants", AssetVersion.Of(ImageIdentity.UploadedGalleryImage(old)))).FullName;
        await File.WriteAllTextAsync(Path.Combine(scaled, "abc-640.jpg"), "scaled");
        var other = await k.UploadAsync(k.OtherUpload);
        var unhashed = await k.UploadAsync(k.Side, hashed: false);

        await k.RemoveAsync();

        await using var db = k.H.CreateContext();
        Assert.Equal(new[] { other, unhashed }.Order(), (await db.WallImages.Select(i => i.Id).ToListAsync()).Order());
        var unwanted = k.Unwanted.Select(EarlierPhotoKit.Hex).ToHashSet();
        var left = await k.EverythingAsync();
        Assert.DoesNotContain(left, f => unwanted.Contains(f.Sha));
        Assert.Empty(Directory.GetFiles(scaled));
        Assert.Contains(left, f => f.Place.EndsWith(".jpg", StringComparison.Ordinal) && f.Sha == EarlierPhotoKit.Hex(k.Side));
    }

    [Fact]
    public async Task AFileThatCannotBeDeleted_DoesNotKeepTheOthers()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        await k.UploadAsync(k.Shown);
        await k.UploadAsync(k.Original);
        var stuck = Substitute.For<IWallImageStorage>();
        stuck.When(s => s.Delete(Arg.Any<string>())).Do(_ => throw new IOException("busy"));

        await k.Service(gallery: stuck).RemoveAsync(k.H.WallId, EarlierPhotoKind.Panel, k.OldPanel);

        stuck.Received(2).Delete(Arg.Any<string>());
        Assert.DoesNotContain(await k.EverythingAsync(), f => f.Place.StartsWith("variants", StringComparison.Ordinal) && f.Place.Contains(EarlierPhotoKit.Hex(k.Shown)));
    }

    [Fact]
    public async Task ItIsRecorded_TheGalleryLeavesItOut_AndASecondRemovalDoesNothing()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        Assert.Contains(await k.H.WallImageService.GetGalleryAsync(k.H.WallId), g => g.Id == k.Reset);

        await k.RemoveAsync();
        await k.RemoveAsync();

        Assert.DoesNotContain(await k.H.WallImageService.GetGalleryAsync(k.H.WallId), g => g.Id == k.Reset);
        await using var db = k.H.CreateContext();
        var entry = await db.ActivityLog.SingleAsync(a => a.Type == ActivityType.WallPhotoRemoved);
        Assert.Equal((k.H.WallId, k.H.Owner.Id, null), (entry.WallId, entry.UserId, entry.Details));
        var kept = await db.WallRemovedPhotos.Where(p => p.WallId == k.H.WallId).ToListAsync();
        Assert.Equal(k.Unwanted.Select(EarlierPhotoKit.Hex).Order(), kept.Select(p => ContentHash.ToHex(p.PhotoSha256)!).Order());
        Assert.All(kept, p => Assert.Equal(k.H.Owner.Id, p.RemovedByUserId));
        Assert.Contains(await db.WallChanges.ToListAsync(), c => c.WallId == k.H.WallId && c.Kind == Contracts.Feed.FeedKinds.WallManifest);
    }

    [Fact]
    public async Task WhoRemovedIt_IsNamelessOnceThatAccountIsDeleted_AndTheHashStays()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        var admin = new User { Identifier = "test__second-admin", DisplayName = "Second Admin" };
        await k.ChangeAsync(db =>
        {
            db.Users.Add(admin);
            db.WallMembers.Add(new WallMember { WallId = k.H.WallId, UserId = admin.Id, Role = WallRole.Admin });
            return Task.CompletedTask;
        });
        k.H.ActingUser = admin;
        await k.RemoveAsync();

        Assert.True(await DeletionFixture.CreateService(k.H, Substitute.For<IBetaVideoStorage>()).DeleteAsync(admin.Id));

        await using var db = k.H.CreateContext();
        var kept = await db.WallRemovedPhotos.Where(p => p.WallId == k.H.WallId).ToListAsync();
        Assert.Equal(k.Unwanted.Count, kept.Count);
        var who = Assert.Single(kept.Select(p => p.RemovedByUserId).Distinct());
        Assert.Equal(PlaceholderIdentity.DisplayName, (await db.Users.SingleAsync(u => u.Id == who)).Name);
    }

    [Fact]
    public async Task AScaledCopyWrittenDuringTheRemoval_GoesWithTheSweep()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        await k.RemoveAsync();
        var sha = EarlierPhotoKit.Hex(k.Shown);
        var late = Path.Combine(k.StorageRoot, "variants", "sha", sha[..2], $"{sha}-1280.jpg");
        await File.WriteAllTextAsync(late, "late");

        Assert.Equal(1, await k.ScaledCopies().DeleteAsync(wallId: null, default));

        Assert.False(File.Exists(late));
    }

    [PostgresFact]
    [Trait("Db", "Postgres")]
    public async Task TheMigration_GoesUp_Down_AndUpAgain()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        for (var round = 0; round < 2; round++)
        {
            await PostgresMigrationTests.MigrateToAsync(database, nameof(AddRemovedWallPhotos));
            Assert.Equal([3L], await ColumnsAsync(database));
            await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddRemovedWallPhotos));
            Assert.Equal([0L], await ColumnsAsync(database));
        }
    }

    private static async Task EveryCopyGoesAsync(PostgresTestDatabase? postgres)
    {
        using var k = new EarlierPhotoKit(postgres);
        await k.SeedAsync();
        var unwanted = k.Unwanted.Select(EarlierPhotoKit.Hex).ToHashSet();
        var before = await k.EverythingAsync();
        Assert.Equal(
            ["history", "original", "panel", "panel", "reset", "wall"],
            before.Where(f => unwanted.Contains(f.Sha) && !f.Place.Contains('.')).Select(f => f.Place).Distinct().Append("panel").Order());

        await k.RemoveAsync();

        var after = await k.EverythingAsync();
        Assert.DoesNotContain(after, f => unwanted.Contains(f.Sha));
        foreach (var kept in new[] { k.Today, k.Side, k.OtherUpload }.Select(EarlierPhotoKit.Hex))
        {
            Assert.Equal(before.Count(f => f.Sha == kept), after.Count(f => f.Sha == kept));
        }

        // Left on disk: today's close-up, the other upload, and today's scaled copies under both keys.
        Assert.Equal(before.Count(f => f.Place.Contains('.')) - 5, after.Count(f => f.Place.Contains('.')));
        await using var db = k.H.CreateContext();
        Assert.Equal(k.LivePanel, (await db.WallScanZooms.SingleAsync()).PanelId);
        Assert.Equal(EarlierPhotoKit.Hex(k.OtherUpload), (await db.WallCapturePhotos.SingleAsync()).ContentHash);
        
        // In the history: today's photo, and a grey one for each the entry named; every key is its bytes' hash.
        var history = await db.JournalBlobs.ToListAsync();
        Assert.Equal(3, history.Count);
        Assert.All(history, b => Assert.Equal(EarlierPhotoKit.Hex(b.Bytes), b.Sha256));
        var entry = await db.ChangeJournalEntries.SingleAsync();
        var named = ChangeJournalValueWriter.BlobShas(entry.BeforeJson).Concat(ChangeJournalValueWriter.BlobShas(entry.AfterJson));
        Assert.Equal(history.Select(b => b.Sha256).Where(s => s != EarlierPhotoKit.Hex(k.Today)).Order(), named.Order());
    }

    private static Task<List<long>> ColumnsAsync(PostgresTestDatabase database) => PostgresRows.QueryAsync(
        database.ConnectionString,
        "SELECT count(*) FROM information_schema.columns WHERE column_name = 'PhotoRemovedAt' OR (table_name = 'WallRemovedPhotos' AND column_name = 'PhotoSha256')",
        r => r.GetInt64(0));

    private static void AssertGreyLike(byte[] photo, byte[] grey)
    {
        using var before = SKBitmap.Decode(photo);
        using var after = SKBitmap.Decode(grey);
        Assert.Equal((before.Width, before.Height), (after.Width, after.Height));
        Assert.Equal(PrivacyPhotos.Orientation(photo), PrivacyPhotos.Orientation(grey));
        Assert.Single(after.Pixels.Distinct());
    }
}
