// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Activities;

/// <summary>A climb logged by grade, in a gym or in none. Its time is always an instant.</summary>
internal sealed class AscentLog(BlocwerkDbContext db, GymAscent ascent, LogPlace place) : IMovableLog
{
    public Guid Id => ascent.Id;

    public Guid? ActivityId
    {
        get => ascent.ActivityId;
        set => ascent.ActivityId = value;
    }

    public LogTime Time => new(ascent.LoggedAt, false);

    public LogPlace Place => place;

    /// <summary>The caller's climb, with its gym; null for one that is not theirs.</summary>
    /// <param name="db">The move's context.</param>
    /// <param name="ascentId">The climb.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The climb, tracked.</returns>
    public static async Task<IMovableLog?> FindAsync(BlocwerkDbContext db, Guid ascentId, Guid userId, CancellationToken ct)
    {
        if (await db.GymAscents.FirstOrDefaultAsync(a => a.Id == ascentId && a.UserId == userId, ct) is not { } ascent)
        {
            return null;
        }

        var name = ascent.GymId is { } gymId
            ? await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).Select(g => g.Name).FirstOrDefaultAsync(ct)
            : null;
        return new AscentLog(db, ascent, new LogPlace(null, ascent.GymId, name));
    }

    public Task ReloadAsync(CancellationToken ct) => db.Entry(ascent).ReloadAsync(ct);

    // A climb by grade names no boulder: any day is right, also in a gym hidden since (its climbs stay the climber's).
    public Task EnsureThereAsync(BlocwerkDbContext db, DateOnly day, DateTimeOffset instant, TimeZoneInfo zone, CancellationToken ct) =>
        Task.CompletedTask;

    public void SetTime(LogTime to, DateTimeOffset instant) => ascent.LoggedAt = instant;
}
