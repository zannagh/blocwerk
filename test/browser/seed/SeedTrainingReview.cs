// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Confirmed versions of Tess's photos for training-review.spec: four that wait for an administrator and one already
/// turned down with a reason. Every picture is drawn here.
/// </summary>
internal static class SeedTrainingReview
{
    private static readonly (string Title, TrainingSource Source, bool Whole, double Sharpness)[] Photos =
    [
        ("Review photo 1", TrainingSource.OwnPhoto, true, 100),
        ("Review photo 2", TrainingSource.Permission, true, 100),
        ("Review photo 3", TrainingSource.OwnPhoto, false, 100),
        ("Review photo 4", TrainingSource.OwnPhoto, true, 12),
        ("Turned down photo", TrainingSource.OwnPhoto, true, 100),
    ];

    public static async Task AddAsync(BlocwerkDbContext db, BlocwerkSettings settings, Guid ownerId)
    {
        var store = TrainingFileStore.For(settings).Files;
        var start = DateTimeOffset.UtcNow.AddHours(-6);
        for (var i = 0; i < Photos.Length; i++)
        {
            var (title, source, whole, sharpness) = Photos[i];
            var wall = SeedDrawnWall.Draw(40 + i);
            var image = await store.SaveAsync(wall.Jpeg, ".jpg", default);
            var at = start.AddMinutes(i);
            var project = new TrainingProject
            {
                OwnerUserId = ownerId, Title = title, Source = source, Sharpness = sharpness,
                State = TrainingProjectState.Confirmed, ImageFile = image, PreviewFile = image,
                ImageHash = $"review-{i}", ImageWidth = SeedDrawnWall.Width, ImageHeight = SeedDrawnWall.Height,
                DetectionState = TrainingDetectionState.Done, CreatedAt = at, UpdatedAt = at,
            };
            var document = Document(project, wall, whole, at);
            var zip = BundleZip.Write(document, wall.Jpeg, "{}");
            var refused = title == "Turned down photo";
            db.TrainingProjects.Add(project);
            db.TrainingBundles.Add(new TrainingBundle
            {
                Id = document.BundleId, ProjectId = project.Id, Version = 1, ConfirmedAt = at,
                File = await store.SaveAsync(zip, ".zip", default), SizeBytes = zip.LongLength,
                Format = BundleDocument.FormatName, Source = source.ToString(),
                RightsDetail = source == TrainingSource.Permission ? "a friend who owns the wall" : null,
                RejectedAt = refused ? at : null,
                RejectionReason = refused ? TrainingRejectReason.Blurred : null,
            });
        }
    }

    private static BundleDocument Document(TrainingProject project, SeedDrawnWall wall, bool whole, DateTimeOffset at) => new()
    {
        BundleId = Guid.NewGuid(),
        ProjectId = project.Id,
        Version = 1,
        ConfirmedAt = at,
        Image = new BundleImage(SeedDrawnWall.Width, SeedDrawnWall.Height, string.Empty, string.Empty, string.Empty, project.Sharpness, 0),
        WholeImageChecked = whole,
        Holds = [.. wall.Outlines.Select((outline, i) => new BundleHold(
            Guid.NewGuid(), BundleGeometry.Box(outline), outline, null, "Manual", null, "Hand", null, null, null, [], [],
            whole || i % 3 == 0, null))],
    };
}
