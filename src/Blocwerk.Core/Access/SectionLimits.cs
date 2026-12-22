// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Blocwerk.Core.Access;

/// <summary>
/// How much one person may add to gym sections in 24 hours, all gyms together. On a wall the invitation is the brake; a
/// section takes anybody signed in. The people who run the gym are not limited. Counted from the activity log, which keeps
/// its entry when the comment or video is deleted, so deleting makes no room.
/// </summary>
public static class SectionLimits
{
    /// <summary>Comments per person in 24 hours.</summary>
    public const int Comments = 30;

    /// <summary>Beta videos per person in 24 hours.</summary>
    public const int Videos = 5;

    /// <summary>Boulders per person in 24 hours, where a gym lets climbers add them.</summary>
    public const int Boulders = 20;

    /// <summary>Boulders one person marks as gone in 24 hours, where a gym lets climbers do that. Counted from the gyms' logs.</summary>
    public const int Archived = 40;

    /// <summary>At so many in one gym its team is told, so that somebody who clears a section does not go unnoticed.</summary>
    public const int ArchivedNotice = 20;

    /// <summary>What somebody at the limit reads.</summary>
    public const string Message = "That's a lot for one day. Please go on tomorrow.";

    /// <summary>Refuses somebody at the limit in the section open on <paramref name="db"/>; does nothing on a wall.</summary>
    /// <param name="db">The caller's context, opened by <see cref="GymClimberAccess"/>. Holding the person's row
    /// (<see cref="LockPersonAsync"/>) makes the count hold for several at once.</param>
    /// <param name="userId">The person.</param>
    /// <param name="type">What they add: a comment, a beta video or a boulder.</param>
    /// <param name="ct">Cancellation.</param>
    /// <exception cref="UserFacingException">They are at the limit.</exception>
    public static async Task EnsureRoomAsync(BlocwerkDbContext db, Guid userId, ActivityType type, CancellationToken ct = default)
    {
        if (db.OpenSectionId is not { } sectionId)
        {
            return;
        }

        var limit = type switch
        {
            ActivityType.CommentAdded => Comments,
            ActivityType.BetaVideoUploaded => Videos,
            ActivityType.BoulderCreated => Boulders,
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
        var since = DateTimeOffset.UtcNow.AddDays(-1);
        var added = await db.ActivityLog.CountAsync(
            e => e.UserId == userId && e.Type == type && e.Timestamp >= since
                && db.Walls.IgnoreQueryFilters().Any(w => w.Id == e.WallId && w.Kind == WallKind.Section), ct);
        if (added < limit)
        {
            return;
        }

        var gymId = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == sectionId).Select(w => w.GymId).FirstAsync(ct);
        if (!await GymClimberAccess.RunsGymAsync(db, gymId!.Value, userId, ct))
        {
            throw new UserFacingException(Message);
        }
    }

    /// <summary>
    /// Holds the person's row until the transaction ends, so that what they do at once is counted one after the other. <c>NO KEY</c>
    /// keeps foreign-key checks of other writes that point at them unblocked. SQLite (tests only) has a single writer anyway.
    /// </summary>
    /// <param name="db">A context with a transaction.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancels the wait.</param>
    public static async Task LockPersonAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct = default)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Users\" WHERE \"Id\" = {userId} FOR NO KEY UPDATE", ct);
        }
    }

    /// <summary>
    /// In a gym section: a transaction that holds the person's row, for a limit that has to hold for several requests at once.
    /// What they add and its entry in the activity log, which the limit is counted from, are saved in it. Null on a wall,
    /// where nothing is limited.
    /// </summary>
    /// <param name="db">The caller's context, opened by <see cref="GymClimberAccess"/>.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <returns>The open transaction, for the caller to commit and dispose of.</returns>
    public static async Task<IDbContextTransaction?> HoldAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct = default)
    {
        if (db.OpenSectionId is null)
        {
            return null;
        }

        var held = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await LockPersonAsync(db, userId, ct);
            return held;
        }
        catch
        {
            await held.DisposeAsync();
            throw;
        }
    }

    /// <summary>Saves what was added to <paramref name="db"/> with its entry, and lets the person's row go.</summary>
    /// <param name="db">The context <paramref name="held"/> belongs to.</param>
    /// <param name="held">What <see cref="HoldAsync"/> returned.</param>
    /// <param name="boulder">The boulder it was added to.</param>
    /// <param name="userId">The person.</param>
    /// <param name="type">What they added.</param>
    public static async Task SaveAsync(BlocwerkDbContext db, IDbContextTransaction held, Boulder boulder, Guid userId, ActivityType type)
    {
        db.ActivityLog.Add(new ActivityLogEntry { WallId = boulder.WallId, BoulderId = boulder.Id, UserId = userId, Type = type });
        await db.SaveChangesAsync();
        await held.CommitAsync();
    }

    /// <summary>Refuses a climber who marked <see cref="Archived"/> boulders as gone already. Bringing one back makes no room.</summary>
    /// <param name="db">A context that holds the person's row (<see cref="LockPersonAsync"/>), or the count can be out of date.</param>
    /// <param name="userId">The person, who does not run the gym.</param>
    /// <param name="ct">Cancellation.</param>
    /// <exception cref="UserFacingException">They are at the limit.</exception>
    public static async Task EnsureRoomToArchiveAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct = default)
    {
        var since = DateTimeOffset.UtcNow.AddDays(-1);
        if (await db.GymLog.CountAsync(e => e.ActorId == userId && e.Type == GymLogType.BoulderArchived && e.Timestamp >= since, ct) >= Archived)
        {
            throw new UserFacingException(Message);
        }
    }
}
