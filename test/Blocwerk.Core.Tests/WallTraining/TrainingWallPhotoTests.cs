// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.PanelCrop;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Training photos from a wall's panel photos: when they are offered and made.</summary>
public sealed class TrainingWallPhotoTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task OneTap_MakesADraftFromEachPanelPhoto_AndASecondTapMakesNothing()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync(new Hold { X = 0.3, Y = 0.4, Radius = 0.05, IsAutoDetected = true });
        Assert.Null(await s.WallPhotos().OfferAsync(h.WallId));
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation));
        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        var offer = await s.WallPhotos().OfferAsync(h.WallId);
        Assert.Equal(
            [new TrainingWallPanel(s.LeftPanel, 0, 0, 1, 1, null), new TrainingWallPanel(s.RightPanel, 1, 0, 0, 0, null)], offer!.Panels);

        var queue = Substitute.For<ITrainingDetectionQueue>();
        var first = await s.WallPhotos(queue: queue).MakeAsync(h.WallId, offer.Generation);
        var second = await s.WallPhotos(queue: queue).MakeAsync(h.WallId, offer.Generation);

        Assert.Equal((2, 0, 0), (first.Made.Count, first.AlreadyThere.Count, first.Refused.Count));
        Assert.Empty(second.Made);
        Assert.Equal(first.Made, second.AlreadyThere);
        queue.Received(2).Enqueue(Arg.Any<Guid>(), h.Owner.Id);
        Assert.Equal(4, s.StoredFiles());
        await using var db = h.CreateContext();
        Assert.All(await db.TrainingProjects.ToListAsync(), p =>
        {
            Assert.Equal((h.Owner.Id, TrainingProjectState.Draft, TrainingDetectionState.Pending), (p.OwnerUserId, p.State, p.DetectionState));
            Assert.Null(p.StatementAcceptedAt);
        });
        Assert.All((await s.WallPhotos().OfferAsync(h.WallId))!.Panels, p => Assert.NotNull(p.ProjectId));
    }

    [Fact]
    public async Task TheSameTapFromTwoPages_MakesEachPhotoOnce()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);

        // The other page's tap runs in full after this one looked for existing photos and before it stores its first.
        var other = new BeforeTransaction(() => s.WallPhotos(slots: new TrainingUploadSlots(s.Settings)).MakeAsync(h.WallId, TrainingScenario.Generation));
        var result = await s.WallPhotos(new InterceptedFactory(h.DbContextFactory.ConnectionString, other)).MakeAsync(h.WallId, TrainingScenario.Generation);

        Assert.True(other.Ran);
        Assert.Equal((0, 2), (result.Made.Count, result.AlreadyThere.Count));
        await using var db = h.CreateContext();
        Assert.Equal(2, await db.TrainingProjects.CountAsync());
        Assert.Equal(4, s.StoredFiles());
    }

    [Fact]
    public async Task NothingIsOffered_WhileTheLookOverWaits_AndAnOlderOfferIsRefused()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        await LookOverAsync(DateTimeOffset.UtcNow);

        Assert.Null(await s.WallPhotos().OfferAsync(h.WallId));
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation));

        await LookOverAsync(null);
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation - 1));
        await using var db = h.CreateContext();
        Assert.Empty(await db.TrainingProjects.ToListAsync());
    }

    [Fact]
    public async Task ARemovedPhoto_IsNotOffered()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        await using (var db = h.CreateContext())
        {
            await db.WallPanels.Where(p => p.Id == s.LeftPanel).ExecuteUpdateAsync(u => u.SetProperty(p => p.PhotoRemovedAt, DateTimeOffset.UtcNow));
        }

        Assert.Equal(s.RightPanel, Assert.Single((await s.WallPhotos().OfferAsync(h.WallId))!.Panels).PanelId);
    }

    [Fact]
    public async Task CroppingThePanel_TakesItsTrainingPhotoBack_AndTheNextTapUsesTheCroppedOne()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var wide = await s.MadeAsync();
        await s.DetectAsync(wide);
        await s.ConfirmAsync(wide);
        var crops = new PanelCropService(h.DbContextFactory, h.CurrentUser, NullLogger<PanelCropService>.Instance, trainingFiles: s.Store);

        await crops.CropAsync(h.WallId, s.LeftPanel, new PanelCropRect(0, 0, 0.9, 1), confirmRemovals: true);

        await using var db = h.CreateContext();
        Assert.Equal(TrainingProjectState.Withdrawn, (await db.TrainingProjects.SingleAsync(p => p.Id == wide)).State);
        Assert.NotNull((await db.TrainingBundles.SingleAsync()).WithdrawnAt);
        Assert.Equal(2, s.StoredFiles());

        var again = await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation);
        var cropped = Assert.Single(again.Made);
        Assert.Equal(1080, (await db.TrainingProjects.SingleAsync(p => p.Id == cropped)).ImageWidth);

        // Undoing the crop shows more again, and says nothing against the narrower photo.
        await crops.UndoAsync(h.WallId, s.LeftPanel);
        Assert.True(await db.TrainingProjects.AnyAsync(p => p.Id == cropped && p.State == TrainingProjectState.Draft));
    }

    /// <summary>An update that left the panel as it was: the same picture, on a panel of its own.</summary>
    [Fact]
    public async Task ThePictureUnderANewerPanel_IsOfferedAsMade_AndCroppingItTakesTheTrainingPhotoBack()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await s.MadeAsync();
        Guid newer;
        await using (var db = h.CreateContext())
        {
            var photo = await db.WallPanels.Where(p => p.Id == s.LeftPanel).Select(p => p.Photo).SingleAsync();
            var panel = new WallPanel { WallId = h.WallId, Col = 0, Generation = TrainingScenario.Generation + 1, Photo = photo, PhotoContentType = "image/jpeg" };
            newer = panel.Id;
            db.WallPanels.Add(panel);
            await db.SaveChangesAsync();
            await db.Walls.Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.CurrentGeneration, panel.Generation));
        }

        var offered = (await s.WallPhotos().OfferAsync(h.WallId))!.Panels.Single(p => p.PanelId == newer);
        Assert.Equal(made, offered.ProjectId);

        var crops = new PanelCropService(h.DbContextFactory, h.CurrentUser, NullLogger<PanelCropService>.Instance, trainingFiles: s.Store);
        await crops.CropAsync(h.WallId, newer, new PanelCropRect(0, 0, 0.9, 1), confirmRemovals: true);

        await using var check = h.CreateContext();
        Assert.False(await check.TrainingProjects.AnyAsync(p => p.Id == made));
        Assert.Equal(2, s.StoredFiles());
    }

    [Fact]
    public async Task ANewMainPhotoOnThePanel_TakesTheOldOnesTrainingPhotoBack_AndTheNextTapUsesTheNewOne()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var old = await s.MadeAsync();
        await s.DetectAsync(old);
        await s.ConfirmAsync(old);
        var walls = new WallService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, trainingFiles: s.Store);

        await walls.UploadPhotoAsync(h.WallId, DrawnPhoto.Jpeg(14, 1000, 900), "image/jpeg", autoDetect: false);

        await using var db = h.CreateContext();
        Assert.Equal(TrainingProjectState.Withdrawn, (await db.TrainingProjects.SingleAsync(p => p.Id == old)).State);
        Assert.NotNull((await db.TrainingBundles.SingleAsync()).WithdrawnAt);
        Assert.Equal(2, s.StoredFiles());
        var again = await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation);
        var made = Assert.Single(again.Made);
        var project = await db.TrainingProjects.SingleAsync(p => p.Id == made);
        Assert.Equal((s.LeftPanel, 1000), (project.SourcePanelId, project.ImageWidth));
    }

    [Fact]
    public async Task ANewMainPhotoThatIsNotSaved_LeavesTheTrainingPhotoAndItsFiles()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await s.MadeAsync();
        await s.DetectAsync(made);
        await s.ConfirmAsync(made);
        var files = s.StoredFiles();
        var walls = new WallService(
            new InterceptedFactory(h.DbContextFactory.ConnectionString, new FailingCommit()),
            h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, trainingFiles: s.Store);

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(
            () => walls.UploadPhotoAsync(h.WallId, DrawnPhoto.Jpeg(14, 1000, 900), "image/jpeg", autoDetect: false));

        Assert.Equal(FailingCommit.Message, failed.Message);
        await using var db = h.CreateContext();
        var project = await db.TrainingProjects.SingleAsync(p => p.Id == made);
        Assert.Equal((TrainingProjectState.Confirmed, (Guid?)s.LeftPanel), (project.State, project.SourcePanelId));
        Assert.Null((await db.TrainingBundles.SingleAsync()).WithdrawnAt);
        Assert.Equal(files, s.StoredFiles());
    }

    [Fact]
    public async Task APanelPictureUploadedByHand_IsNotOfferedAgain_AndNothingOfTheWallTakesItBack()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.MadeAsync();
        await using (var db = h.CreateContext())
        {
            // The left photo as if uploaded by hand: the same picture, tied to no wall.
            await db.TrainingProjects.Where(p => p.SourcePanelId == s.LeftPanel).ExecuteUpdateAsync(
                u => u.SetProperty(p => p.SourceWallId, (Guid?)null).SetProperty(p => p.SourcePanelId, (Guid?)null));
        }

        var result = await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation);

        Assert.Empty(result.Made);
        var offer = await s.WallPhotos().OfferAsync(h.WallId);
        Assert.All(offer!.Panels, p => Assert.NotNull(p.ProjectId));
        await s.Consents().SwitchOffAsync(h.WallId);
        await using var check = h.CreateContext();
        var upload = await check.TrainingProjects.SingleAsync();
        Assert.Equal((s.LeftPanel, null), (upload.SourcePanelId, upload.SourceWallId));
    }

    [Fact]
    public async Task AFullQuota_RefusesThePhoto_AndLeavesNoFile()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        s.Settings.Training.MaxProjectsPerUser = 1;

        var result = await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation);

        Assert.Single(result.Made);
        Assert.Equal(s.RightPanel, Assert.Single(result.Refused).PanelId);
        Assert.Equal(2, s.StoredFiles());
    }

    private async Task LookOverAsync(DateTimeOffset? since)
    {
        await using var db = h.CreateContext();
        await db.Walls.Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.LookOverPendingSince, since));
    }
}
