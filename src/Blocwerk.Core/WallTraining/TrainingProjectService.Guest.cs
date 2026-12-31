// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <content>Uploads of a visitor without an account.</content>
public sealed partial class TrainingProjectService
{
    public const string QueueFull = "Many photos are waiting to be read at the moment. Try again later, or sign in.";

    /// <summary>From this many waiting photos of visitors on, a visitor's new one is refused.</summary>
    internal const int MaxWaitingGuestPhotos = 20;

    private async Task<TrainingUploader> UploaderAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        if (!gate.IsGuest)
        {
            return new TrainingUploader(await gate.EnabledOwnerAsync(db, ct));
        }

        var owner = await gate.OwnerAsync(db, ct);
        if (!await gate.GuestsMayAddAsync(db, ct))
        {
            throw new UnauthorizedAccessException(TrainingGate.SignInMessage);
        }

        await EnsureQueueRoomAsync(db, ct);
        if (owner == TrainingOwner.NothingYet)
        {
            return NewUploader();
        }

        await AcceptNoticeAsync(db, owner.Id, ct);
        await gate.EnsureEnabledAsync(db, owner, ct);
        return new TrainingUploader(owner);
    }

    private TrainingUploader NewUploader()
    {
        if (visitor?.AcceptedNotice != TrainingNotice.Version)
        {
            throw new UnauthorizedAccessException(TrainingGate.NoticeUnreadMessage);
        }

        var secret = TrainingGuests.NewSecret();
        var now = clock.GetUtcNow();
        var guest = new TrainingGuest
        {
            SecretHash = TrainingGuests.Hash(secret),
            CreatedAt = now,
            LastSeenAt = now,
            NoticeVersion = TrainingNotice.Version,
            NoticeReadAt = now,
        };
        return new TrainingUploader(TrainingOwner.ForGuest(guest.Id), guest, secret);
    }

    // A guest who read an earlier text says with the upload that they accept this one.
    private async Task AcceptNoticeAsync(BlocwerkDbContext db, Guid guestId, CancellationToken ct)
    {
        if (visitor?.AcceptedNotice != TrainingNotice.Version)
        {
            return;
        }

        var now = clock.GetUtcNow();
        await db.TrainingGuests.Where(g => g.Id == guestId && g.NoticeVersion != TrainingNotice.Version)
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.NoticeVersion, TrainingNotice.Version).SetProperty(g => g.NoticeReadAt, now), ct);
    }

    private static async Task EnsureQueueRoomAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var waiting = await db.TrainingProjects.CountAsync(
            p => p.OwnerGuestId != null && p.State == TrainingProjectState.Draft
                && (p.DetectionState == TrainingDetectionState.Pending || p.DetectionState == TrainingDetectionState.Running),
            ct);
        if (waiting >= MaxWaitingGuestPhotos)
        {
            throw new TrainingRefusedException(QueueFull);
        }
    }

    // Writes the guest's row, so that signing in cannot move the photos and remove the guest around this upload: one of
    // the two waits for the other, and a photo is never left without its owner.
    private async Task HoldGuestAsync(BlocwerkDbContext db, Guid guestId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (await db.TrainingGuests.Where(g => g.Id == guestId).ExecuteUpdateAsync(s => s.SetProperty(g => g.LastSeenAt, now), ct) == 0)
        {
            throw new UnauthorizedAccessException(TrainingGate.SignInMessage);
        }
    }

    // Inside the upload's transaction: an account or the level changed meanwhile is seen here.
    private async Task EnsureStillAllowedAsync(BlocwerkDbContext db, TrainingUploader uploader, CancellationToken ct)
    {
        if (uploader.NewGuest is { } guest)
        {
            if (!await gate.GuestsMayAddAsync(db, ct))
            {
                throw new UnauthorizedAccessException(TrainingGate.SignInMessage);
            }

            db.TrainingGuests.Add(guest);
            return;
        }

        await gate.EnsureEnabledAsync(db, uploader.Owner, ct);
        if (uploader.Owner.GuestId is { } guestId)
        {
            await HoldGuestAsync(db, guestId, ct);
        }

        if (uploader.Owner.UserId is { } userId && !await db.Users.AnyAsync(u => u.Id == userId && u.DeletedAt == null, ct))
        {
            throw new UnauthorizedAccessException("This account no longer exists.");
        }
    }
}
