// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A wall with two drawn panel photos whose owner is switched on, and the services of the wall's switch.</summary>
internal sealed partial class TrainingScenario
{
    public const int Generation = 3;

    public Guid LeftPanel { get; private set; }

    public Guid RightPanel { get; private set; }

    public TrainingWallConsentService Consents(TrainingGate? gate = null, IDbContextFactory<BlocwerkDbContext>? factory = null) =>
        new(factory ?? Harness.DbContextFactory, gate ?? Gate(), Store, NullLogger<TrainingWallConsentService>.Instance);

    /// <summary>The service; <paramref name="storing"/> is the database of the part that stores each photo.</summary>
    public TrainingWallPhotoService WallPhotos(
        IDbContextFactory<BlocwerkDbContext>? storing = null, ITrainingDetectionQueue? queue = null, TrainingUploadSlots? slots = null)
    {
        var turns = slots ?? Slots;
        var store = new TrainingWallPhotoStore(
            storing ?? Harness.DbContextFactory, Gate(), new TrainingQuota(Settings), new TrainingImageIntake(Settings, Converter), Store, turns);
        return new TrainingWallPhotoService(
            Harness.DbContextFactory,
            Gate(),
            store,
            turns,
            queue ?? Substitute.For<ITrainingDetectionQueue>(),
            NullLogger<TrainingWallPhotoService>.Instance);
    }

    /// <summary>The wall after a finished update: two panels, holds as given, the owner acting. The switch is still off.</summary>
    public async Task SeedPanelsAsync(params Hold[] onLeft)
    {
        await using (var db = Harness.CreateContext())
        {
            await db.Walls.Where(w => w.Id == Harness.WallId).ExecuteUpdateAsync(s => s.SetProperty(w => w.CurrentGeneration, Generation));
            var left = new WallPanel { WallId = Harness.WallId, Col = 0, Generation = Generation, Photo = DrawnPhoto.Jpeg(11), PhotoContentType = "image/jpeg" };
            var right = new WallPanel { WallId = Harness.WallId, Col = 1, Generation = Generation, Photo = DrawnPhoto.Jpeg(12), PhotoContentType = "image/jpeg" };
            db.WallPanels.AddRange(left, right);
            (LeftPanel, RightPanel) = (left.Id, right.Id);
            foreach (var hold in onLeft)
            {
                (hold.WallId, hold.WallPanelId, hold.Generation) = (Harness.WallId, left.Id, Generation);
                db.Holds.Add(hold);
            }

            await db.SaveChangesAsync();
        }

        ActAs(Admin);
        await Access().SetEnabledAsync(Harness.Owner.Id, true);
        ActAs(Harness.Owner);
    }

    /// <summary><see cref="SeedPanelsAsync"/>, switched on, and a training photo made from each panel; returns the left one's.</summary>
    public async Task<Guid> MadeAsync(params Hold[] onLeft)
    {
        await SeedPanelsAsync(onLeft);
        await Consents().SwitchOnAsync(Harness.WallId, TrainingWallStatement.Version);
        await WallPhotos().MakeAsync(Harness.WallId, Generation);
        await using var db = Harness.CreateContext();
        return await db.TrainingProjects.Where(p => p.SourcePanelId == LeftPanel).Select(p => p.Id).SingleAsync();
    }

    /// <summary>The detector answers with these holds and its answer is stored.</summary>
    public async Task DetectAsync(Guid projectId, params DetectedHold[] found)
    {
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).Returns([.. found]);
        await Runner(detector).RunAsync(projectId, CancellationToken.None);
    }

    /// <summary>States the source and checks the whole photo, all but the confirm itself.</summary>
    public async Task ReadyToConfirmAsync(Guid projectId)
    {
        await Projects().SaveRightsAsync(projectId, new TrainingRights(TrainingSource.OwnPhoto, null, null, null, null, true));
        await Drafts().SaveAreasAsync(projectId, await StampAsync(projectId), [], wholeImageChecked: true);
    }

    public async Task ConfirmAsync(Guid projectId)
    {
        await ReadyToConfirmAsync(projectId);
        await Bundles().ConfirmAsync(projectId, await StampAsync(projectId));
    }

    /// <summary>The bundle the project would freeze now.</summary>
    public async Task<BundleDocument> DocumentAsync(Guid projectId)
    {
        await using var db = Harness.CreateContext();
        var project = await db.TrainingProjects.SingleAsync(p => p.Id == projectId);
        var image = await Store.Files.ReadAsync(project.ImageFile, CancellationToken.None);
        return TrainingBundleBuilder.Build(project, image!, Guid.NewGuid(), 1, null, DateTimeOffset.UtcNow).Document;
    }
}
