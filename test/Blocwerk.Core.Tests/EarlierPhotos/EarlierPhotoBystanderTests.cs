// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.PanelCrop;
using Blocwerk.Core.Tests.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.EarlierPhotos;

/// <summary>
/// A removal deletes for good, so: every picture that was not asked for is byte for byte what it was, on this wall and on a
/// second one that has the very same photo, and "Undo crop" and "Undo update" still bring back the real one.
/// </summary>
public class EarlierPhotoBystanderTests
{
    private static readonly PanelCropRect Cut = new(0.1, 0.1, 0.8, 0.8);

    [Fact]
    public Task AnotherWallThatCroppedTheSamePhoto_GetsItBackWithUndoCrop() => OtherWallsCropAsync(null);

    [PostgresFact]
    [Trait("Db", "Postgres")]
    public Task AnotherWallThatCroppedTheSamePhoto_GetsItBackWithUndoCrop_OnPostgres() => OtherWallsCropAsync(PostgresTestDatabase.Create());

    [Fact]
    public async Task ThisWallsCroppedPhotoOfToday_ComesBackWithUndoCrop()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var crops = Crops(f.Harness, f.Queue);
        await crops.CropAsync(f.Harness.WallId, f.PanelId, Cut, confirmRemovals: true);
        var unwanted = await EarlierPanelAsync(f.Harness, f.Harness.WallId, -1, TestImages.Noise(60, 40));

        await RemoveAsync(f.Harness, f.Harness.WallId, unwanted);

        await crops.UndoAsync(f.Harness.WallId, f.PanelId);
        Assert.Equal(f.OriginalPhoto, (await f.LoadPanelAsync()).Photo);
    }

    [Fact]
    public async Task AnotherWallsUpdateOverTheSamePhoto_CanStillBeUndone()
    {
        using var s = await UndoScenario.UpdatedAsync();
        byte[] shared;
        await using (var db = s.H.CreateContext())
        {
            shared = (await db.WallPanels.SingleAsync(p => p.Id == s.CentreId)).Photo!;
        }

        var (wall, panel) = await WallWithEarlierAsync(s.H, shared);

        await RemoveAsync(s.H, wall, panel);

        await s.UndoAsync();
        await AssertMiddleAsync(s.H, s.WallId, shared);
    }

    [Fact]
    public async Task ThisWallsLastUpdate_CanStillBeUndone_AfterAnOlderPhotoWent()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var unwanted = await EarlierPanelAsync(s.H, s.WallId, 1, TestImages.Noise(60, 40));

        await RemoveAsync(s.H, s.WallId, unwanted);

        await s.UndoAsync();
        await AssertMiddleAsync(s.H, s.WallId, [1, 2, 3]);
    }

    [Fact]
    public async Task ACopyAnotherWallsHistoryPointsAt_Stays_AlsoWhenNoRowShowsItAnyMore()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var shared = TestImages.Noise(80, 60);
        var (first, unwanted) = await WallWithEarlierAsync(h, shared);
        var (_, others) = await WallWithEarlierAsync(h, TestImages.Noise(50, 30));
        var sha = ContentHash.ToHex(ContentHash.Of(shared))!;
        await using (var db = h.CreateContext())
        {
            var batch = new ChangeJournalBatch { Label = "adhoc" };
            db.ChangeJournalBatches.Add(batch);
            db.JournalBlobs.Add(new JournalBlob { Sha256 = sha, Bytes = shared, Len = shared.Length });
            db.ChangeJournalEntries.Add(new ChangeJournalEntry
            {
                BatchId = batch.Id, EntityType = nameof(WallPanel), KeyJson = $"{{\"Id\":\"{others}\"}}", Op = ChangeJournalOp.Update,
                BeforeJson = $"{{\"Photo\":{{\"$blob\":\"{sha}\",\"len\":{shared.Length}}}}}",
            });
            await db.SaveChangesAsync();
        }

        await RemoveAsync(h, first, unwanted);

        await using var check = h.CreateContext();
        Assert.Equal(shared, (await check.JournalBlobs.SingleAsync()).Bytes);
    }

    private static async Task OtherWallsCropAsync(PostgresTestDatabase? postgres)
    {
        using var f = new PanelCropFixture(postgres);
        await f.SeedAsync();
        var crops = Crops(f.Harness, f.Queue);
        await crops.CropAsync(f.Harness.WallId, f.PanelId, Cut, confirmRemovals: true);
        var (wall, unwanted) = await WallWithEarlierAsync(f.Harness, f.OriginalPhoto);

        await RemoveAsync(f.Harness, wall, unwanted);

        var undone = await crops.UndoAsync(f.Harness.WallId, f.PanelId);
        Assert.True(undone.RevertedFromJournal);
        Assert.Equal(f.OriginalPhoto, (await f.LoadPanelAsync()).Photo);
    }

    /// <summary>Removes the photo, and checks that no picture changed but the one row asked for.</summary>
    private static async Task RemoveAsync(WallTestHarness h, Guid wallId, Guid panelId)
    {
        var before = await PicturesAsync(h);
        var service = new EarlierPhotoService(
            h.DbContextFactory,
            h.CurrentUser,
            Substitute.For<ICaptureFileStore>(),
            new RemovedPhotoFiles(h.RootContextFactory, Substitute.For<IImageVariantEraser>()),
            new GalleryCopies(Substitute.For<IWallImageStorage>()),
            NullLogger<EarlierPhotoService>.Instance);

        await service.RemoveAsync(wallId, EarlierPhotoKind.Panel, panelId);

        var after = await PicturesAsync(h);
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        Assert.Equal([$"panel {panelId}"], before.Where(p => after[p.Key] != p.Value).Select(p => p.Key));
    }

    /// <summary>Every stored picture by its row, as the hash of its bytes.</summary>
    private static async Task<Dictionary<string, string>> PicturesAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var all = new List<(string Row, byte[] Bytes)>();
        all.AddRange((await db.Walls.IgnoreQueryFilters().Where(w => w.Photo != null).ToListAsync()).Select(w => ($"wall {w.Id}", w.Photo!)));
        all.AddRange((await db.WallPanels.IgnoreQueryFilters().Where(p => p.Photo != null).ToListAsync()).Select(p => ($"panel {p.Id}", p.Photo!)));
        all.AddRange((await db.WallPanelCrops.IgnoreQueryFilters().ToListAsync()).Select(c => ($"original {c.WallPanelId}", c.OriginalPhoto)));
        all.AddRange((await db.WallResets.IgnoreQueryFilters().Where(r => r.PreviousPhoto != null).ToListAsync()).Select(r => ($"reset {r.Id}", r.PreviousPhoto!)));
        all.AddRange((await db.JournalBlobs.ToListAsync()).Select(b => ($"history {b.Sha256}", b.Bytes)));
        return all.ToDictionary(p => p.Row, p => EarlierPhotoKit.Hex(p.Bytes));
    }

    /// <summary>One more wall of the same owner: <paramref name="photo"/> is its earlier one, another one is today's.</summary>
    private static async Task<(Guid Wall, Guid Panel)> WallWithEarlierAsync(WallTestHarness h, byte[] photo)
    {
        var wall = new Wall { Name = "First", OwnerId = h.Owner.Id, CurrentGeneration = 2 };
        await using var db = h.CreateContext();
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = h.Owner.Id, Role = WallRole.Admin });
        db.WallPanels.Add(new WallPanel { WallId = wall.Id, Generation = 2, Photo = TestImages.Noise(90, 70), PhotoContentType = "image/jpeg" });
        await db.SaveChangesAsync();
        return (wall.Id, await EarlierPanelAsync(h, wall.Id, 1, photo));
    }

    private static async Task<Guid> EarlierPanelAsync(WallTestHarness h, Guid wallId, int generation, byte[] photo)
    {
        var panel = new WallPanel { WallId = wallId, Generation = generation, Photo = photo, PhotoContentType = "image/jpeg" };
        await using var db = h.CreateContext();
        db.WallPanels.Add(panel);
        await db.SaveChangesAsync();
        return panel.Id;
    }

    private static async Task AssertMiddleAsync(WallTestHarness h, Guid wallId, byte[] photo)
    {
        await using var db = h.CreateContext();
        var today = await db.WallPanels.Where(p => p.WallId == wallId && p.Col == 0 && p.Photo != null).OrderByDescending(p => p.Generation).FirstAsync();
        Assert.Equal(photo, today.Photo);
    }

    /// <summary>The service as production wires it: with the change history and its way back.</summary>
    private static PanelCropService Crops(WallTestHarness h, IHoldRefinementQueue queue)
    {
        var journal = new ChangeJournal();
        var factory = new JournallingDbContextFactory(h.DbContextFactory.ConnectionString, journal);
        return new PanelCropService(
            factory, h.CurrentUser, NullLogger<PanelCropService>.Instance,
            changeJournal: journal, refinementQueue: queue, reverter: new ChangeJournalReverter(factory, journal));
    }
}
