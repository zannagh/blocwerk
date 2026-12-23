// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace Blocwerk.Core.Tests.EarlierPhotos;

/// <summary>
/// A wall in its third version whose earlier middle photo is everywhere such a photo can be: on its panel row (cropped,
/// with the original beside it), in the reset the gallery reads, in the change history with an earlier cut, among a
/// capture's uploads, as close-up tiles, as scaled copies under both kinds of key, and live on a demo copy.
/// </summary>
internal sealed class EarlierPhotoKit : IDisposable
{
    private readonly string storage = Path.Combine(Path.GetTempPath(), "bwk-earlier-photos", Guid.NewGuid().ToString("N"));

    public EarlierPhotoKit(PostgresTestDatabase? postgres = null)
    {
        H = new WallTestHarness(postgres);
        var settings = new BlocwerkSettings();
        settings.WallImage.StoragePath = storage;
        Files = new FileSystemCaptureFileStore(settings);
        Gallery = new FileSystemWallImageStorage(settings);
        Variants = new FileSystemImageVariantCache(settings, NullLogger<FileSystemImageVariantCache>.Instance);
    }

    public WallTestHarness H { get; }

    public ICaptureFileStore Files { get; }

    public IWallImageStorage Gallery { get; }

    public FileSystemImageVariantCache Variants { get; }

    public Guid OldPanel { get; } = Guid.NewGuid();

    public Guid LivePanel { get; } = Guid.NewGuid();

    public Guid SidePanel { get; } = Guid.NewGuid();

    public Guid Reset { get; } = Guid.NewGuid();

    public Guid DemoWall { get; } = Guid.NewGuid();

    public Guid Capture { get; } = Guid.NewGuid();

    /// <summary>Gets the earlier photo before it was cropped, turned by its orientation tag.</summary>
    public byte[] Original { get; } = TestImages.WithExifOrientation(TestImages.Noise(120, 80), 6);

    /// <summary>Gets the earlier photo as it was shown last.</summary>
    public byte[] Shown { get; } = TestImages.WithExifOrientation(TestImages.Noise(100, 60), 6);

    /// <summary>Gets a cut of it that was replaced by <see cref="Shown"/> and is in the change history only.</summary>
    public byte[] FirstCut { get; } = TestImages.Noise(90, 50);

    public byte[] Today { get; } = TestImages.Noise(140, 90);

    public byte[] Side { get; } = TestImages.Noise(70, 70);

    public byte[] OtherUpload { get; } = TestImages.Noise(66, 44);

    /// <summary>Gets every picture that must be gone afterwards.</summary>
    public IReadOnlyList<byte[]> Unwanted => [Original, Shown, FirstCut];

    public string StorageRoot => storage;

    public static string Hex(byte[] bytes) => ContentHash.ToHex(ContentHash.Of(bytes))!;

    public RemovedPhotoFiles ScaledCopies() => new(H.RootContextFactory, Variants);

    public EarlierPhotoService Service(IKioskContext? kiosk = null, IWallImageStorage? gallery = null, ILogger<EarlierPhotoService>? log = null) => new(
        H.DbContextFactory, H.CurrentUser, Files, ScaledCopies(), new GalleryCopies(gallery ?? Gallery), log ?? NullLogger<EarlierPhotoService>.Instance, kiosk);

    /// <summary>An upload in the wall's gallery.</summary>
    public async Task<Guid> UploadAsync(byte[] photo, bool hashed = true)
    {
        var temp = Gallery.CreateTempPath(".jpg");
        await File.WriteAllBytesAsync(temp, photo);
        var image = new WallImage
        {
            WallId = H.WallId, StoragePath = Gallery.Commit(temp, ".jpg"), ContentType = "image/jpeg", SizeBytes = photo.Length,
            Sha256 = hashed ? ContentHash.Of(photo) : null,
        };
        await ChangeAsync(db =>
        {
            db.WallImages.Add(image);
            return Task.CompletedTask;
        });
        return image.Id;
    }

    public Task RemoveAsync() => Service().RemoveAsync(H.WallId, EarlierPhotoKind.Panel, OldPanel);

    public async Task ChangeAsync(Func<BlocwerkDbContext, Task> change)
    {
        await using var db = H.CreateContext();
        await change(db);
        await db.SaveChangesAsync();
    }

    public async Task SeedAsync()
    {
        await H.SeedWallAsync(holdCount: 0, generation: 3);
        await ChangeAsync(async db =>
        {
            var wall = await db.Walls.SingleAsync(w => w.Id == H.WallId);
            (wall.Photo, wall.PhotoContentType) = (Today, "image/jpeg");
            db.WallPanels.AddRange(
                Panel(OldPanel, H.WallId, 0, 2, Shown), Panel(LivePanel, H.WallId, 0, 3, Today), Panel(SidePanel, H.WallId, 1, 2, Side));
            db.WallPanelCrops.Add(new WallPanelCrop
            {
                WallPanelId = OldPanel, OriginalPhoto = Original, OriginalPhotoContentType = "image/jpeg", Width = 0.8, Height = 0.7,
            });
            db.WallResets.Add(new WallReset
            {
                Id = Reset, WallId = H.WallId, Generation = 2, PreviousPhoto = Shown, PreviousPhotoContentType = "image/jpeg", ResetByUserId = H.Owner.Id,
            });
            AddHistory(db);
            AddDemo(db);
            await AddCloseUpsAsync(db);
            await AddCaptureAsync(db);
        });
        await AddScaledCopiesAsync();
    }

    /// <summary><see cref="FirstCut"/> as the photo of an even earlier version, with a close-up and an upload of its own.</summary>
    public Task AlsoShowFirstCutAsync() => ChangeAsync(async db =>
    {
        var panel = Guid.NewGuid();
        db.WallPanels.Add(Panel(panel, H.WallId, 0, 1, FirstCut));
        db.WallScanZooms.Add(new WallScanZoom
        {
            PanelId = panel, PhotoSha256 = ContentHash.Of(FirstCut)!, Width = 90, Height = 50, TileSize = 64, FadeFrom = 1, FadeTo = 2,
        });
        db.WallCapturePhotos.Add(new WallCapturePhoto
        {
            CaptureId = Capture, Index = 3, ContentHash = Hex(FirstCut), SizeBytes = FirstCut.Length, Width = 90, Height = 50,
            StoredPath = await Files.SaveAsync(FirstCut, ".jpg", default),
        });
    });

    /// <summary>Every picture the database and the files still hold, named by where it is.</summary>
    public async Task<List<(string Place, string Sha)>> EverythingAsync()
    {
        await using var db = H.CreateContext();
        var found = new List<(string Place, byte[] Bytes)>();
        found.AddRange((await db.Walls.IgnoreQueryFilters().Where(w => w.Photo != null).Select(w => w.Photo!).ToListAsync()).Select(b => ("wall", b)));
        found.AddRange((await db.WallPanels.IgnoreQueryFilters().Where(p => p.Photo != null).Select(p => p.Photo!).ToListAsync()).Select(b => ("panel", b)));
        found.AddRange((await db.WallPanelCrops.IgnoreQueryFilters().Select(c => c.OriginalPhoto).ToListAsync()).Select(b => ("original", b)));
        found.AddRange((await db.WallResets.IgnoreQueryFilters().Where(r => r.PreviousPhoto != null).Select(r => r.PreviousPhoto!).ToListAsync()).Select(b => ("reset", b)));
        found.AddRange((await db.JournalBlobs.Select(b => b.Bytes).ToListAsync()).Select(b => ("history", b)));
        found.AddRange(Directory.GetFiles(storage, "*", SearchOption.AllDirectories).Select(f => (Path.GetRelativePath(storage, f), File.ReadAllBytes(f))));
        return found.ConvertAll(f => (f.Place, Hex(f.Bytes)));
    }

    public void Dispose()
    {
        H.Dispose();
        if (Directory.Exists(storage))
        {
            Directory.Delete(storage, recursive: true);
        }
    }

    private static WallPanel Panel(Guid id, Guid wallId, int col, int generation, byte[] photo) => new()
    {
        Id = id, WallId = wallId, Col = col, Generation = generation, Photo = photo, PhotoContentType = "image/jpeg",
    };

    /// <summary>The original under its own hash, the shown cut under the hash it had before its metadata was removed.</summary>
    private void AddHistory(BlocwerkDbContext db)
    {
        var uncleaned = Hex([9, 9, 9]);
        db.JournalBlobs.AddRange(Blob(Hex(Original), Original), Blob(uncleaned, Shown), Blob(Hex(FirstCut), FirstCut), Blob(Hex(Today), Today));
        var batch = new ChangeJournalBatch { Label = "panel-crop" };
        db.ChangeJournalBatches.Add(batch);
        db.ChangeJournalEntries.Add(new ChangeJournalEntry
        {
            BatchId = batch.Id,
            EntityType = nameof(WallPanel),
            KeyJson = $"{{\"Id\":\"{OldPanel}\"}}",
            Op = ChangeJournalOp.Update,
            BeforeJson = $"{{\"Photo\":{{\"$blob\":\"{Hex(Original)}\",\"len\":{Original.Length}}}}}",
            AfterJson = $"{{\"Photo\":{{\"$blob\":\"{Hex(FirstCut)}\",\"len\":{FirstCut.Length}}}}}",
        });
    }

    private static JournalBlob Blob(string key, byte[] bytes) => new() { Sha256 = key, Bytes = bytes, Len = bytes.Length };

    private void AddDemo(BlocwerkDbContext db)
    {
        db.Walls.Add(new Wall
        {
            Id = DemoWall, Name = "Demo", OwnerId = H.Owner.Id, IsDemo = true, DemoSourceWallId = H.WallId, CurrentGeneration = 1,
            Photo = Shown, PhotoContentType = "image/jpeg",
        });
        db.WallPanels.Add(Panel(Guid.NewGuid(), DemoWall, 0, 1, Shown));
    }

    private async Task AddCloseUpsAsync(BlocwerkDbContext db)
    {
        foreach (var (panel, photo, tile) in new[] { (OldPanel, Original, new byte[] { 31, 1 }), (LivePanel, Today, new byte[] { 31, 2 }) })
        {
            var zoom = new WallScanZoom { PanelId = panel, PhotoSha256 = ContentHash.Of(photo)!, Width = 100, Height = 60, TileSize = 64, FadeFrom = 1, FadeTo = 2 };
            db.WallScanZooms.Add(zoom);
            db.WallScanFiles.Add(new WallScanFile
            {
                Kind = WallScanFileKind.Tile, ZoomId = zoom.Id, ContentType = "image/webp", SizeBytes = tile.Length, Sha256 = ContentHash.Of(tile),
                StoredPath = await Files.SaveAsync(tile, ".webp", default),
            });
        }
    }

    private async Task AddCaptureAsync(BlocwerkDbContext db)
    {
        db.WallCaptures.Add(new WallCapture { Id = Capture, WallId = H.WallId, CreatedByUserId = H.Owner.Id, Status = WallCaptureStatus.Succeeded });
        var index = 1;
        foreach (var bytes in new[] { Original, OtherUpload })
        {
            db.WallCapturePhotos.Add(new WallCapturePhoto
            {
                CaptureId = Capture, Index = index++, ContentHash = Hex(bytes), SizeBytes = bytes.Length, Width = 120, Height = 80,
                StoredPath = await Files.SaveAsync(bytes, ".jpg", default),
            });
        }
    }

    /// <summary>A copy by hash for each photo, and one in the old kind of folder for the earlier one.</summary>
    private async Task AddScaledCopiesAsync()
    {
        var root = Path.Combine(storage, "variants");
        foreach (var photo in new[] { Original, Shown, Today })
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "sha", Hex(photo)[..2])).FullName;
            await File.WriteAllTextAsync(Path.Combine(folder, $"{Hex(photo)}-640.jpg"), $"scaled {Hex(photo)}");
        }

        foreach (var panel in new[] { OldPanel, LivePanel })
        {
            var old = Directory.CreateDirectory(Path.Combine(root, AssetVersion.Of(ImageIdentity.PanelPhoto(panel, ImageIdentity.LiveSlot)))).FullName;
            await File.WriteAllTextAsync(Path.Combine(old, "abc-640.jpg"), $"scaled {panel}");
        }
    }
}
