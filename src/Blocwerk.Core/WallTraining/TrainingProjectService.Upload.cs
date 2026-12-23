// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

public sealed partial class TrainingProjectService
{
    public async Task EnsureCanUploadAsync(long declaredBytes, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.EnabledOwnerAsync(db, ct);
        await quota.EnsureRoomAsync(db, user.Id, declaredBytes, ct);
    }

    public Task<Guid> CreateAsync(byte[] upload, CancellationToken ct = default) =>
        CreateAsync(new MemoryStream(upload, writable: false), ct);

    public async Task<Guid> CreateAsync(Stream upload, CancellationToken ct = default)
    {
        Guid userId;
        await using (var db = await dbContextFactory.CreateDbContextAsync(ct))
        {
            userId = (await gate.EnabledOwnerAsync(db, ct)).Id;
            await quota.EnsureRoomAsync(db, userId, 0, ct);
        }

        using var mine = slots.EnterUser(userId);
        var received = await ReceiveAsync(upload, ct);
        try
        {
            using var turn = await slots.EnterIntakeAsync(ct);
            var bytes = await store.Files.ReadAsync(received, ct) ?? [];
            if (bytes.Length == 0)
            {
                throw new TrainingRefusedException("The photo is empty.");
            }

            var image = await intake.PrepareAsync(bytes, ct);
            var id = await StoreAsync(image, ct);
            detections?.Enqueue(id, userId);
            return id;
        }
        finally
        {
            DeleteFiles(Guid.Empty, [received]);
        }
    }

    // To disk as it arrives and never beyond the limit, so a waiting upload holds no memory.
    private async Task<string> ReceiveAsync(Stream upload, CancellationToken ct)
    {
        try
        {
            return await store.Files.SaveStreamAsync(upload, ".upload", slots.MaxUploadBytes, ct);
        }
        catch (CaptureFileTooLargeException)
        {
            throw new TrainingRefusedException($"The photo is larger than {TrainingUsage.Megabytes(slots.MaxUploadBytes)} MB.");
        }
    }

    private async Task<Guid> StoreAsync(TrainingPreparedImage image, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.OwnerAsync(db);

        // The checks and the insert in one serializable transaction: an account erased or switched off meanwhile
        // either is seen here or makes one of the two transactions fail, never leaves a project behind.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await TrainingGate.EnsureEnabledAsync(db, user, ct);
        if (!await db.Users.AnyAsync(u => u.Id == user.Id && u.DeletedAt == null, ct))
        {
            throw new UnauthorizedAccessException("This account no longer exists.");
        }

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
            await transaction.CommitAsync(ct);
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
            .Where(p => p.OwnerUserId == userId && p.ImageHash == hash && p.State != TrainingProjectState.Withdrawn)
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
