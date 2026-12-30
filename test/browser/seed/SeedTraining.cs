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
/// the one of wall-editor-window.spec.mjs, which no other spec changes.
/// </summary>
internal static class SeedTraining
{
    public const string Title = "Seeded photo";

    // Photos ready to confirm, per browser. The confirm test withdraws the one it takes, so each attempt (a CI retry, a
    // --repeat-each run) needs a fresh one.
    private const int ReadyPerBrowser = 24;

    // Photos to go through hold by hold, per browser: every attempt answers one from its beginning.
    private const int LookOverPerBrowser = 4;

    /// <returns>The id of the photo for the new editor.</returns>
    public static async Task<Guid> AddAsync(BlocwerkDbContext db, BlocwerkSettings settings, Guid ownerId)
    {
        db.TrainingNoticeReads.Add(new TrainingNoticeRead { UserId = ownerId, TextVersion = TrainingNotice.Version, ReadAt = DateTimeOffset.UtcNow });
        await AddOneAsync(db, settings, ownerId, Title, 77, ready: false);

        // Ready photos of their own per browser, so a test that confirms and withdraws never takes another browser's.
        foreach (var (browser, offset) in new[] { ("chromium", 1000), ("webkit", 2000) })
        {
            for (var i = 1; i <= ReadyPerBrowser; i++)
            {
                await AddOneAsync(db, settings, ownerId, $"Ready photo {browser} {i}", offset + i, ready: true);
            }

            for (var i = 0; i < LookOverPerBrowser; i++)
            {
                await AddOneAsync(db, settings, ownerId, $"Look over {browser} {i}", offset + 500 + i, ready: false, Hold(0.4, 0.75, confidence: 0.3));
                await AddOneAsync(db, settings, ownerId, $"Two taps {browser} {i}", offset + 600 + i, ready: false, Hold(0.4, 0.75, confidence: 0.3));
            }
        }

        return await AddOneAsync(db, settings, ownerId, "Window photo", 78, ready: false);
    }

    /// <summary>
    /// People with Wall Training on who have not read what the photos are used for: one per browser and attempt, because
    /// each reads it only once.
    /// </summary>
    public static Dictionary<string, SeededUser> AddReaders(BlocwerkDbContext db, Func<string, User> addUser)
    {
        var readers = new Dictionary<string, SeededUser>();
        foreach (var name in new[] { "chromium", "webkit" }.SelectMany(b => Enumerable.Range(0, 3).Select(i => $"reader-{b}-{i}")))
        {
            var user = addUser(name);
            db.TrainingAccesses.Add(new TrainingAccess { UserId = user.Id, EnabledByUserId = user.Id, EnabledAt = DateTimeOffset.UtcNow });
            readers[name] = new SeededUser(user.Id, user.DisplayName);
        }

        return readers;
    }

    private static async Task<Guid> AddOneAsync(BlocwerkDbContext db, BlocwerkSettings settings, Guid ownerId, string title, int seed, bool ready, params TrainingHold[] more)
    {
        var store = TrainingFileStore.For(settings).Files;
        var photo = SeedImages.Jpeg(1600, 1200, seed);
        var image = await store.SaveAsync(photo, ".jpg", default);
        var preview = await store.SaveAsync(photo, ".jpg", default);
        var proposal = new TrainingLabels
        {
            Holds = [Hold(0.3, 0.4), Hold(0.6, 0.6), .. more],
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

    private static TrainingHold Hold(double x, double y, double confidence = 0.8) => new()
    {
        Id = Guid.NewGuid(),
        X = x,
        Y = y,
        Radius = 0.04,
        OutlineSource = HoldOutlineSource.AutoCircle,
        Confidence = confidence,
    };
}
