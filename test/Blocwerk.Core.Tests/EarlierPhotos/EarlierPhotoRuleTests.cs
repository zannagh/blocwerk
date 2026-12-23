// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.WallUndo;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.EarlierPhotos;

/// <summary>Which earlier photos can be removed, by whom, and what no longer works afterwards.</summary>
public class EarlierPhotoRuleTests
{
    [Fact]
    public async Task TheList_HasReplacedPhotosOnly_AndSaysWhatIsRemoved()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();

        var photo = Assert.Single(await k.Service().ListAsync(k.H.WallId));
        Assert.Equal((EarlierPhotoKind.Panel, k.OldPanel, 2, false, null), (photo.Kind, photo.Id, photo.Generation, photo.IsTodays, photo.RemovedAt));

        await k.RemoveAsync();

        Assert.NotNull(Assert.Single(await k.Service().ListAsync(k.H.WallId)).RemovedAt);
    }

    [Fact]
    public async Task APhotoOnlyAResetKept_IsListedAndRemoved()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        var photo = TestImages.Noise(40, 40);
        var reset = new WallReset { WallId = k.H.WallId, Generation = 1, PreviousPhoto = photo, ResetByUserId = k.H.Owner.Id };
        await k.ChangeAsync(db =>
        {
            db.WallResets.Add(reset);
            return Task.CompletedTask;
        });
        Assert.Contains(await k.Service().ListAsync(k.H.WallId), p => p.Kind == EarlierPhotoKind.Reset && p.Id == reset.Id);

        await k.Service().RemoveAsync(k.H.WallId, EarlierPhotoKind.Reset, reset.Id);

        Assert.DoesNotContain(await k.EverythingAsync(), f => f.Sha == EarlierPhotoKit.Hex(photo));
        Assert.Contains(await k.EverythingAsync(), f => f.Sha == EarlierPhotoKit.Hex(k.Shown));
    }

    [Fact]
    public async Task TodaysPhoto_IsRefused_AlsoAnUnchangedSidePanel_AndAnotherCutOfTheSamePicture()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        await AssertRefusedAsync(k, k.LivePanel);
        await AssertRefusedAsync(k, k.SidePanel);

        // As after an undo and a new crop: today's photo is cut from the same original.
        await k.ChangeAsync(db =>
        {
            db.WallPanelCrops.Add(new WallPanelCrop { WallPanelId = k.LivePanel, OriginalPhoto = k.Original, Width = 1, Height = 1 });
            return Task.CompletedTask;
        });
        await AssertRefusedAsync(k, k.OldPanel);
        Assert.True((await k.Service().ListAsync(k.H.WallId)).Single(p => p.Id == k.OldPanel).IsTodays);
        Assert.Contains(await k.EverythingAsync(), f => f.Sha == EarlierPhotoKit.Hex(k.Shown));
    }

    [Fact]
    public async Task OnlyAWallAdmin_AndNeverATablet()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(k.H.WallId);
        await Assert.ThrowsAsync<KioskRestrictedException>(() => k.Service(kiosk).RemoveAsync(k.H.WallId, EarlierPhotoKind.Panel, k.OldPanel));

        foreach (var role in new[] { WallRole.Member, WallRole.Moderator })
        {
            k.H.ActingUser = await k.H.AddMemberAsync($"{role}@test", role);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(k.RemoveAsync);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => k.Service().ListAsync(k.H.WallId));
        }

        Assert.Contains(await k.EverythingAsync(), f => f.Sha == EarlierPhotoKit.Hex(k.Shown));
    }

    [Fact]
    public async Task AnotherWallsPhoto_IsNotFoundThroughThisWall()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        var foreign = Guid.NewGuid();
        await k.ChangeAsync(db =>
        {
            var wall = new Wall { Name = "Other", OwnerId = k.H.Owner.Id };
            db.Walls.Add(wall);
            db.WallPanels.Add(new WallPanel { Id = foreign, WallId = wall.Id, Generation = 1, Photo = k.OtherUpload });
            return Task.CompletedTask;
        });

        await Assert.ThrowsAsync<UserFacingException>(() => k.Service().RemoveAsync(k.H.WallId, EarlierPhotoKind.Panel, foreign));
    }

    [Fact]
    public async Task WhileAnUpdateIsOpen_ItIsRefused()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        await k.ChangeAsync(db =>
        {
            db.WallPanels.Add(new WallPanel { WallId = k.H.WallId, Col = 2, Generation = 4, StagedPhoto = [1] });
            return Task.CompletedTask;
        });

        var refusal = await Assert.ThrowsAsync<UserFacingException>(k.RemoveAsync);

        Assert.Equal(WallUndoGuard.OtherUpdateMessage, refusal.Message);
    }

    [Fact]
    public async Task TheUpdateThatReplacedIt_CannotBeUndoneAnyMore_AndSaysWhy()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var preview = await s.PreviewAsync();
        var files = Substitute.For<Core.Capture.ICaptureFileStore>();
        var service = new EarlierPhotoService(
            s.H.DbContextFactory, s.H.CurrentUser, files, new RemovedPhotoFiles(s.H.RootContextFactory, Substitute.For<IImageVariantEraser>()),
            new GalleryCopies(Substitute.For<IWallImageStorage>()),
            NullLogger<EarlierPhotoService>.Instance);

        await service.RemoveAsync(s.WallId, EarlierPhotoKind.Panel, s.CentreId);

        var why = await Assert.ThrowsAsync<UserFacingException>(() => s.Service().PreviewAsync(s.WallId));
        Assert.Equal(WallUndoPlanner.RemovedPhotoMessage, why.Message);
        await Assert.ThrowsAsync<UserFacingException>(() => s.Service().UndoAsync(s.WallId, preview.RecordId, preview.Version));
    }

    [Fact]
    public async Task TheWallsIndex_NamesTheRemovedPhotos_UntilOneIsUploadedAgain()
    {
        using var k = new EarlierPhotoKit();
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        Assert.Null((await f.Service().IndexAsync(f.WallId, DocumentAudience.Members, default))!.RemovedPhotos);
        await using (var db = f.Harness.CreateContext())
        {
            db.WallRemovedPhotos.AddRange(new[] { k.Shown, k.Side }.Select(p => new WallRemovedPhoto
            {
                WallId = f.WallId, PhotoSha256 = Core.Assets.ContentHash.Of(p)!, RemovedByUserId = f.Harness.Owner.Id,
            }));
            db.WallPanels.Add(new WallPanel { WallId = f.WallId, Col = 4, Photo = k.Side });
            await db.SaveChangesAsync();
        }

        var index = await f.Service().IndexAsync(f.WallId, DocumentAudience.Members, default);

        Assert.Equal([EarlierPhotoKit.Hex(k.Shown)], index!.RemovedPhotos);
    }

    private static async Task AssertRefusedAsync(EarlierPhotoKit k, Guid panel)
    {
        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => k.Service().RemoveAsync(k.H.WallId, EarlierPhotoKind.Panel, panel));
        Assert.Equal(EarlierPhotoService.TodaysMessage, refusal.Message);
    }
}
