// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Activities;

/// <summary>A tick on a home wall's boulder or on a gym section's boulder.</summary>
internal sealed class AttemptLog(BlocwerkDbContext db, Attempt attempt, LogPlace place) : IMovableLog
{
    public Guid Id => attempt.Id;

    public Guid? ActivityId
    {
        get => attempt.ActivityId;
        set => attempt.ActivityId = value;
    }

    public LogTime Time => new(attempt.Timestamp, !PersonDay.IsTap(attempt.Timestamp, attempt.TimeIsWallClock));

    public LogPlace Place => place;

    /// <summary>The caller's tick, with its place; null for one that is not theirs.</summary>
    /// <param name="db">The move's context.</param>
    /// <param name="attemptId">The tick.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The tick, tracked.</returns>
    public static async Task<IMovableLog?> FindAsync(BlocwerkDbContext db, Guid attemptId, Guid userId, CancellationToken ct)
    {
        if (await db.Attempts.FirstOrDefaultAsync(a => a.Id == attemptId && a.UserId == userId, ct) is not { } attempt)
        {
            return null;
        }

        // Only what the answer and the grouping need: whether the boulder may be moved is checked on the new day.
        var wall = await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == attempt.BoulderId)
            .Select(b => new { b.Wall.Id, b.Wall.Kind, b.Wall.GymId, b.Wall.Name, GymName = b.Wall.Gym != null ? b.Wall.Gym.Name : null })
            .SingleAsync(ct);
        var place = wall.Kind == WallKind.Section ? new LogPlace(null, wall.GymId, wall.GymName) : new LogPlace(wall.Id, null, wall.Name);
        return new AttemptLog(db, attempt, place);
    }

    public Task ReloadAsync(CancellationToken ct) => db.Entry(attempt).ReloadAsync(ct);

    public async Task EnsureThereAsync(BlocwerkDbContext db, DateOnly day, DateTimeOffset instant, TimeZoneInfo zone, CancellationToken ct)
    {
        IQueryable<Boulder> boulder;
        if (place.GymId is { } gymId)
        {
            // Opens the boulder's section for this context; a closed one, or a gym the caller may not climb in now, is gone.
            if (!await GymClimberAccess.OpenForBoulderAsync(db, attempt.BoulderId, attempt.UserId, SectionAccess.TakePart, ct))
            {
                throw new InvalidOperationException(LogMoveService.BoulderGoneMessage);
            }

            var sections = db.Walls.Where(w => w.GymId == gymId && w.Kind == WallKind.Section).Select(w => w.Id);
            boulder = db.Boulders.Where(b => b.Id == attempt.BoulderId && sections.Contains(b.WallId));
        }
        else
        {
            if (!await db.Walls.AnyAsync(w => w.Id == place.WallId, ct))
            {
                throw new InvalidOperationException(LogMoveService.BoulderGoneMessage);
            }

            boulder = db.Boulders.Where(b => b.Id == attempt.BoulderId && b.WallId == place.WallId && b.CreatedAt <= instant);
        }

        if (!await GymDayRules.Hung(boulder, day, zone).AnyAsync(ct))
        {
            throw new UserFacingException(LogMoveService.NotThereMessage);
        }
    }

    public void SetTime(LogTime to, DateTimeOffset instant)
    {
        // A picked clock time is stored as the clock showed it, at offset zero (as a climb added afterwards is).
        attempt.Timestamp = to.IsWallClock
            ? new DateTimeOffset(DateTime.SpecifyKind(to.Stored.DateTime, DateTimeKind.Unspecified), TimeSpan.Zero)
            : instant;
        attempt.TimeIsWallClock = to.IsWallClock;
    }
}
