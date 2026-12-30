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
        var user = await gate.EnabledOwnerAsync(db, ct);
        await quota.EnsureRoomAsync(db, user.Id, declaredBytes, ct);
        await quota.EnsureTotalRoomAsync(db, declaredBytes, ct);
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
            await quota.EnsureTotalRoomAsync(db, 0, ct);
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
        var bytes = image.Image.LongLength + image.Preview.LongLength;
        await quota.EnsureTotalRoomAsync(db, bytes, ct);

        // The checks and the insert in one serializable transaction: an account erased or switched off meanwhile
        // either is seen here or makes one of the two transactions fail, never leaves a project behind.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await gate.EnsureEnabledAsync(db, user, ct);
        if (!await db.Users.AnyAsync(u => u.Id == user.Id && u.DeletedAt == null, ct))
        {
            throw new UnauthorizedAccessException("This account no longer exists.");
        }

        await quota.EnsureRoomAsync(db, user.Id, bytes, ct);
        await EnsureNewPhotoAsync(db, user.Id, image.Hash, ct);

        var saved = new List<string>();
        try
        {
            saved.Add(await store.Files.SaveAsync(image.Image, ".jpg", ct));
            saved.Add(await store.Files.SaveAsync(image.Preview, ".jpg", ct));
            var now = clock.GetUtcNow();
            var project = image.ToProject(user.Id, $"Photo of {now:yyyy-MM-dd HH:mm}", saved[0], saved[1], now);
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
}
