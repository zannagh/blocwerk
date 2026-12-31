// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

public sealed partial class TrainingProjectService
{
    public async Task EnsureCanUploadAsync(long declaredBytes, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var uploader = await UploaderAsync(db, ct);
        await quota.EnsureRoomAsync(db, uploader.Owner, declaredBytes, ct);
        await quota.EnsureTotalRoomAsync(db, uploader.Owner, declaredBytes, ct);
    }

    public Task<Guid> CreateAsync(byte[] upload, CancellationToken ct = default) =>
        CreateAsync(new MemoryStream(upload, writable: false), ct);

    public async Task<Guid> CreateAsync(Stream upload, CancellationToken ct = default)
    {
        TrainingUploader uploader;
        await using (var db = await dbContextFactory.CreateDbContextAsync(ct))
        {
            uploader = await UploaderAsync(db, ct);
            await quota.EnsureRoomAsync(db, uploader.Owner, 0, ct);
            await quota.EnsureTotalRoomAsync(db, uploader.Owner, 0, ct);
        }

        using var mine = slots.EnterUser(uploader.Owner.Id);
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
            var id = await StoreAsync(image, uploader, ct);
            detections?.Enqueue(id, uploader.Owner.Id, uploader.Owner.IsGuest);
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

    private async Task<Guid> StoreAsync(TrainingPreparedImage image, TrainingUploader uploader, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var owner = uploader.Owner;
        var bytes = image.Image.LongLength + image.Preview.LongLength;
        await quota.EnsureTotalRoomAsync(db, owner, bytes, ct);
        if (owner.IsGuest)
        {
            // Counted again: other visitors' photos joined the line while this one was read.
            await EnsureQueueRoomAsync(db, ct);
        }

        // The checks and the insert in one serializable transaction: an account erased or switched off meanwhile
        // either is seen here or makes one of the two transactions fail, never leaves a project behind.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await EnsureStillAllowedAsync(db, uploader, ct);
        await quota.EnsureRoomAsync(db, owner, bytes, ct);
        await EnsureNewPhotoAsync(db, owner, image.Hash, ct);

        var saved = new List<string>();
        try
        {
            saved.Add(await store.Files.SaveAsync(image.Image, ".jpg", ct));
            saved.Add(await store.Files.SaveAsync(image.Preview, ".jpg", ct));
            var now = clock.GetUtcNow();
            var project = image.ToProject(owner, $"Photo of {now:yyyy-MM-dd HH:mm}", saved[0], saved[1], now);
            db.TrainingProjects.Add(project);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            if (uploader.Secret is { } secret)
            {
                visitor!.Remember(secret);
            }

            return project.Id;
        }
        catch
        {
            store.TryDelete(saved);
            throw;
        }
    }

    private static async Task EnsureNewPhotoAsync(BlocwerkDbContext db, TrainingOwner owner, string hash, CancellationToken ct)
    {
        var existing = await db.TrainingProjects
            .OwnedBy(owner)
            .Where(p => p.ImageHash == hash && p.State != TrainingProjectState.Withdrawn)
            .Select(p => p.Title)
            .FirstOrDefaultAsync(ct);
        if (existing is not null)
        {
            throw new TrainingRefusedException($"You already uploaded this photo: \"{existing}\".");
        }
    }
}
