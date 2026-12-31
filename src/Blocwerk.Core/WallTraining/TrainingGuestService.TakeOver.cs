// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining;

/// <content>Moving a guest's photos to an account.</content>
public sealed partial class TrainingGuestService
{
    /// <summary>
    /// Moves every photo of the browser's guest to the account and ends the guest, or nothing when the account has no room
    /// for all of them. Returns how many moved. The caller makes sure that this is the person's own browser session.
    /// </summary>
    /// <exception cref="TrainingRefusedException">The account has no room; the photos stay with the browser.</exception>
    public Task<int> TakeOverAsync(string secret, Guid userId, CancellationToken ct = default) =>
        TrainingConflicts.RetryOnceAsync(() => TakeOverOnceAsync(secret, userId, ct));

    // Serializable, so that two moves or an upload at the same moment cannot both count the same room.
    private async Task<int> TakeOverOnceAsync(string secret, Guid userId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var guest = await TrainingGuests.FindAsync(db, secret, ct);
        if (guest is null)
        {
            return 0;
        }

        // The guest's row first: an upload that writes it at this moment is waited for, and then moved along.
        var now = clock.GetUtcNow();
        await db.TrainingGuests.Where(g => g.Id == guest.Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.LastSeenAt, now), ct);
        await EnsureRoomForAsync(db, userId, guest.Id, ct);
        var moved = await db.TrainingProjects.Where(p => p.OwnerGuestId == guest.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.OwnerUserId, userId).SetProperty(p => p.OwnerGuestId, (Guid?)null), ct);
        await db.TrainingGuests.Where(g => g.Id == guest.Id).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Wall Training: {Count} photos of a visitor moved to account {UserId}.", moved, userId);
        return moved;
    }

    private async Task EnsureRoomForAsync(BlocwerkDbContext db, Guid userId, Guid guestId, CancellationToken ct)
    {
        var quota = new TrainingQuota(settings);
        var mine = await quota.UsageAsync(db, TrainingOwner.ForUser(userId), ct);
        var theirs = await quota.UsageAsync(db, TrainingOwner.ForGuest(guestId), ct);
        if (theirs.Projects > 0 && (mine.Projects + theirs.Projects > mine.MaxProjects || mine.Bytes + theirs.Bytes > mine.MaxBytes))
        {
            throw new TrainingRefusedException(
                $"Your account has no room for these photos: it holds at most {mine.MaxProjects} photos and "
                + $"{TrainingUsage.Megabytes(mine.MaxBytes)} MB. Delete some photos in your account, or sign out and delete some "
                + "of these, then try again. Until then they stay in this browser.");
        }
    }
}
