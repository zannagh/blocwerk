// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Tess's training photo "Seeded photo" with detection done and two proposed holds, for the labelling tests: the browser
/// app has no detector model, so an uploaded photo always ends with detection failed.
/// </summary>
internal static class SeedTraining
{
    public const string Title = "Seeded photo";

    public static async Task AddAsync(BlocwerkDbContext db, BlocwerkSettings settings, Guid ownerId)
    {
        var store = TrainingFileStore.For(settings).Files;
        var photo = SeedImages.Jpeg(1600, 1200, 77);
        var image = await store.SaveAsync(photo, ".jpg", default);
        var preview = await store.SaveAsync(photo, ".jpg", default);
        var proposal = new TrainingLabels
        {
            Holds = [Hold(0.3, 0.4), Hold(0.6, 0.6)],
            Model = new TrainingModelInfo { Name = "seed.onnx" },
        };
        var now = DateTimeOffset.UtcNow;
        db.TrainingProjects.Add(new TrainingProject
        {
            OwnerUserId = ownerId,
            Title = Title,
            State = TrainingProjectState.Draft,
            ImageFile = image,
            PreviewFile = preview,
            ImageHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(photo)),
            ImageWidth = 1600,
            ImageHeight = 1200,
            StoredBytes = photo.LongLength * 2,
            Sharpness = 100,
            DetectionState = TrainingDetectionState.Done,
            DetectionAttempts = 1,
            ProposalJson = proposal.ToJson(),
            DraftJson = (proposal with { Model = null }).ToJson(),
            EditStamp = 1,
            CreatedAt = now,
            UpdatedAt = now,
        });
    }

    private static TrainingHold Hold(double x, double y) => new()
    {
        Id = Guid.NewGuid(),
        X = x,
        Y = y,
        Radius = 0.04,
        OutlineSource = HoldOutlineSource.AutoCircle,
        Confidence = 0.8,
    };
}
