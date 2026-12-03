// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

public sealed partial class TrainingProjectService
{
    // One photo at a time: a large one takes hundreds of megabytes while it is decoded, and the quota and duplicate
    // checks stay true until its row is written.
    private static readonly SemaphoreSlim Intake = new(1, 1);

    public async Task EnsureCanUploadAsync(long declaredBytes, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.EnabledOwnerAsync(db, ct);
        await quota.EnsureRoomAsync(db, user.Id, declaredBytes, ct);
    }

    public async Task<Guid> CreateAsync(byte[] upload, CancellationToken ct = default)
    {
        if (upload.LongLength == 0)
        {
            throw new TrainingRefusedException("The photo is empty.");
        }

        await EnsureCanUploadAsync(0, ct);
        await Intake.WaitAsync(ct);
        try
        {
            var image = await intake.PrepareAsync(upload, ct);
            return await StoreAsync(image, ct);
        }
        finally
        {
            Intake.Release();
        }
    }

    private async Task<Guid> StoreAsync(TrainingPreparedImage image, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.EnabledOwnerAsync(db, ct);
        var bytes = image.Image.LongLength + image.Preview.LongLength;
        await quota.EnsureRoomAsync(db, user.Id, bytes, ct);
        await EnsureNewPhotoAsync(db, user.Id, image.Hash, ct);

        var saved = new List<string>();
        try
        {
            saved.Add(await store.Files.SaveAsync(image.Image, ".jpg", ct));
            saved.Add(await store.Files.SaveAsync(image.Preview, ".jpg", ct));
            var project = Row(user.Id, image, saved[0], saved[1], bytes);
            db.TrainingProjects.Add(project);
            await db.SaveChangesAsync(ct);
            return project.Id;
        }
        catch
        {
            store.TryDelete(saved);
            throw;
        }
    }

    private static async Task EnsureNewPhotoAsync(BlocwerkDbContext db, Guid userId, string hash, CancellationToken ct)
    {
        var existing = await db.TrainingProjects
            .Where(p => p.OwnerUserId == userId && p.ImageHash == hash)
            .Select(p => p.Title)
            .FirstOrDefaultAsync(ct);
        if (existing is not null)
        {
            throw new TrainingRefusedException($"You already uploaded this photo: \"{existing}\".");
        }
    }

    private TrainingProject Row(Guid userId, TrainingPreparedImage image, string imageFile, string previewFile, long bytes)
    {
        var now = clock.GetUtcNow();
        return new TrainingProject
        {
            OwnerUserId = userId,
            Title = $"Photo of {now:yyyy-MM-dd HH:mm}",
            ImageFile = imageFile,
            PreviewFile = previewFile,
            ImageHash = image.Hash,
            ImageWidth = image.Width,
            ImageHeight = image.Height,
            StoredBytes = bytes,
            SimilarityHash = image.SimilarityHash,
            MirrorSimilarityHash = image.MirrorSimilarityHash,
            Sharpness = image.Sharpness,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }
}
