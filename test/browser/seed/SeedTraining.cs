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
/// app has no detector model, so an uploaded photo always ends with detection failed. One photo more, "Window photo", is
/// the one the harness switches the new editor on for, so the others keep today's.
/// </summary>
internal static class SeedTraining
{
    public const string Title = "Seeded photo";

    // Photos ready to confirm, per browser. The confirm test withdraws the one it takes, so each attempt (a CI retry, a
    // --repeat-each run) needs a fresh one.
    private const int ReadyPerBrowser = 24;

    /// <returns>The id of the photo for the new editor.</returns>
    public static async Task<Guid> AddAsync(BlocwerkDbContext db, BlocwerkSettings settings, Guid ownerId)
    {
        await AddOneAsync(db, settings, ownerId, Title, 77, ready: false);

        // Ready photos of their own per browser, so a test that confirms and withdraws never takes another browser's.
        foreach (var (browser, offset) in new[] { ("chromium", 1000), ("webkit", 2000) })
        {
            for (var i = 1; i <= ReadyPerBrowser; i++)
            {
                await AddOneAsync(db, settings, ownerId, $"Ready photo {browser} {i}", offset + i, ready: true);
            }
        }

        return await AddOneAsync(db, settings, ownerId, "Window photo", 78, ready: false);
    }

    private static async Task<Guid> AddOneAsync(BlocwerkDbContext db, BlocwerkSettings settings, Guid ownerId, string title, int seed, bool ready)
    {
        var store = TrainingFileStore.For(settings).Files;
        var photo = SeedImages.Jpeg(1600, 1200, seed);
        var image = await store.SaveAsync(photo, ".jpg", default);
        var preview = await store.SaveAsync(photo, ".jpg", default);
        var proposal = new TrainingLabels
        {
            Holds = [Hold(0.3, 0.4), Hold(0.6, 0.6)],
            Model = new TrainingModelInfo { Name = "seed.onnx" },
        };
        var now = DateTimeOffset.UtcNow;
        var project = new TrainingProject
        {
            OwnerUserId = ownerId,
            Title = title,
            Source = ready ? TrainingSource.OwnPhoto : TrainingSource.NotStated,
            StatementVersion = ready ? TrainingStatement.Version : null,
            StatementAcceptedAt = ready ? now : null,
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
            DraftJson = (proposal with { Model = null, WholeImageChecked = ready }).ToJson(),
            EditStamp = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.TrainingProjects.Add(project);
        return project.Id;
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
