// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.EarlierPhotos;

/// <summary>What the list says beside each photo: until when it was shown, whether the undo needs it, and who removed it.</summary>
public class EarlierPhotoFactsTests
{
    [Fact]
    public async Task APhotoTheUndoNeeds_SaysUntilWhen_AndNoLongerOnceItIsRemoved()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var until = (await s.PreviewAsync()).Until;
        var service = Service(s);

        var photo = Assert.Single(await service.ListAsync(s.WallId));

        await using var db = s.H.CreateContext();
        Assert.Equal((s.CentreId, until, null), (photo.Id, photo.EndsUndoOf, photo.RemovedBy));
        Assert.Equal((await db.WallResets.SingleAsync(r => r.WallId == s.WallId)).ResetAt, photo.Until);

        await service.RemoveAsync(s.WallId, photo.Kind, photo.Id);

        var removed = Assert.Single(await service.ListAsync(s.WallId));
        Assert.Equal((s.H.Owner.Name, null), (removed.RemovedBy, removed.EndsUndoOf));
        Assert.Equal(photo.Until, removed.Until);
    }

    [Fact]
    public async Task AWallWithoutAnUndo_NamesNone_AndThePhotoEndsWithTheNextOne()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();

        var photo = Assert.Single(await k.Service().ListAsync(k.H.WallId));

        await using var db = k.H.CreateContext();
        Assert.Null(photo.EndsUndoOf);
        Assert.Equal((await db.WallResets.SingleAsync(r => r.Id == k.Reset)).ResetAt, photo.Until);
    }

    [Fact]
    public async Task AnUpdateThatAddedAPanel_HasNoUndoToLose()
    {
        using var s = await UndoScenario.UpdatedAsync(newCell: true);
        await Assert.ThrowsAsync<UserFacingException>(s.PreviewAsync);

        Assert.Null(Assert.Single(await Service(s).ListAsync(s.WallId)).EndsUndoOf);
    }

    [Fact]
    public async Task PhotosThatCameTogether_StandUnderTheUpdateThatReplacedEachOfThem()
    {
        using var k = new EarlierPhotoKit();
        await k.H.SeedWallAsync(holdCount: 0, generation: 3);
        var first = DateTimeOffset.UtcNow.AddDays(-40);
        var second = DateTimeOffset.UtcNow.AddDays(-3);

        // Centre and left came with version 1; the first update replaced only the centre, the second one both.
        var (centre1, left1, centre2) = (Panel(k, 0, 1, 1, first.AddDays(-50)), Panel(k, -1, 1, 2, first.AddDays(-50)), Panel(k, 0, 2, 3, first));
        await k.ChangeAsync(db =>
        {
            db.WallPanels.AddRange(centre1, left1, centre2, Panel(k, 0, 3, 4, second), Panel(k, -1, 3, 5, second));
            db.WallResets.AddRange(Reset(k, centre1, first), Reset(k, centre2, second));
            return Task.CompletedTask;
        });

        var photos = await k.Service().ListAsync(k.H.WallId);

        Assert.Equal(new HashSet<Guid> { left1.Id, centre2.Id }, photos.Take(2).Select(p => p.Id).ToHashSet());
        Assert.All(photos.Take(2), p => Assert.Equal((3, second), (p.ReplacedBy, p.Until)));
        Assert.Equal((centre1.Id, 2, first), (photos[2].Id, photos[2].ReplacedBy, photos[2].Until));
        Assert.Equal(3, photos.Count);
    }

    [Fact]
    public async Task TheOldVersionsPanel_SaysItsPhotoWasRemoved()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        var panels = new WallPanelService(
            k.H.DbContextFactory, k.H.CurrentUser, k.H.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);
        Assert.DoesNotContain(await panels.GetPanelsAsync(k.H.WallId, 2), p => p.PhotoRemoved);

        await k.RemoveAsync();

        Assert.Equal([k.OldPanel], (await panels.GetPanelsAsync(k.H.WallId, 2)).Where(p => p.PhotoRemoved).Select(p => p.Id));
        Assert.DoesNotContain(await panels.GetPanelsAsync(k.H.WallId, 3), p => p.PhotoRemoved);
    }

    private static WallPanel Panel(EarlierPhotoKit k, int col, int generation, byte photo, DateTimeOffset at) => new()
    {
        WallId = k.H.WallId, Col = col, Generation = generation, Photo = [photo], PhotoContentType = "image/jpeg", CreatedAt = at,
    };

    private static WallReset Reset(EarlierPhotoKit k, WallPanel centre, DateTimeOffset at) => new()
    {
        WallId = k.H.WallId, Generation = centre.Generation, PreviousPhoto = centre.Photo!, PreviousPhotoContentType = "image/jpeg",
        ResetAt = at, ResetByUserId = k.H.Owner.Id,
    };

    private static EarlierPhotoService Service(UndoScenario s) => new(
        s.H.DbContextFactory,
        s.H.CurrentUser,
        Substitute.For<Core.Capture.ICaptureFileStore>(),
        new RemovedPhotoFiles(s.H.RootContextFactory, Substitute.For<IImageVariantEraser>()),
        new GalleryCopies(Substitute.For<IWallImageStorage>()),
        NullLogger<EarlierPhotoService>.Instance);
}
