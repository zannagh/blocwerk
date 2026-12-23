// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.EarlierPhotos;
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

    private static EarlierPhotoService Service(UndoScenario s) => new(
        s.H.DbContextFactory,
        s.H.CurrentUser,
        Substitute.For<Core.Capture.ICaptureFileStore>(),
        new RemovedPhotoFiles(s.H.RootContextFactory, Substitute.For<IImageVariantEraser>()),
        new GalleryCopies(Substitute.For<IWallImageStorage>()),
        NullLogger<EarlierPhotoService>.Instance);
}
