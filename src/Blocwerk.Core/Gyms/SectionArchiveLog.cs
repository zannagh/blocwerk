// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Who marked which boulder as gone, from the gym's log. The entry has the same time as the boulder's
/// <see cref="Boulder.ArchivedAt"/>, so an entry counts only while the boulder is still in the archive because of it: not after
/// it was brought back and archived again by somebody else, or with a reset.
/// </summary>
internal static class SectionArchiveLog
{
    /// <summary>
    /// How long before a boulder something else may have been marked as gone to be undone together with it. What somebody rightly
    /// marked long ago stays gone.
    /// </summary>
    public static readonly TimeSpan UndoneTogether = TimeSpan.FromDays(7);

    /// <summary>Archives the boulder and records who did it. The caller saves.</summary>
    /// <param name="db">A context opened for the section.</param>
    /// <param name="boulder">The boulder, tracked.</param>
    /// <param name="gymId">Its gym.</param>
    /// <param name="actorId">Who marks it as gone.</param>
    public static void Archive(BlocwerkDbContext db, Boulder boulder, Guid gymId, Guid actorId)
    {
        var now = DateTimeOffset.UtcNow;
        (boulder.IsArchived, boulder.ArchivedAt) = (true, now);
        db.GymLog.Add(new GymLogEntry { GymId = gymId, ActorId = actorId, Type = GymLogType.BoulderArchived, Details = Details(boulder.Id), Timestamp = now });
    }

    /// <summary>How many boulders of the gym this person marked as gone in the last 24 hours.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="gymId">The gym.</param>
    /// <param name="actorId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The number.</returns>
    public static Task<int> CountTodayAsync(BlocwerkDbContext db, Guid gymId, Guid actorId, CancellationToken ct)
    {
        var since = DateTimeOffset.UtcNow.AddDays(-1);
        return db.GymLog.CountAsync(e => e.GymId == gymId && e.ActorId == actorId && e.Type == GymLogType.BoulderArchived && e.Timestamp >= since, ct);
    }

    /// <summary>Who marked the boulder as gone, or null when it went otherwise: with a reset, taken down, or before this was recorded.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="boulder">The boulder.</param>
    /// <param name="gymId">Its gym.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The person's id.</returns>
    public static async Task<Guid?> ArchiverAsync(BlocwerkDbContext db, Boulder boulder, Guid gymId, CancellationToken ct)
    {
        if (!boulder.IsArchived || boulder.TakenDown is not null)
        {
            return null;
        }

        var details = Details(boulder.Id);
        var entries = await db.GymLog.AsNoTracking()
            .Where(e => e.GymId == gymId && e.Type == GymLogType.BoulderArchived && e.Details == details)
            .Select(e => new { e.ActorId, e.Timestamp }).ToListAsync(ct);
        return entries.Find(e => e.Timestamp == boulder.ArchivedAt)?.ActorId;
    }

    /// <summary>
    /// The boulders in the gym's open sections that are in the archive because this person marked them as gone, by section, the
    /// latest first. None that was taken down, and none they marked before a time.
    /// </summary>
    /// <param name="db">Any context of the caller, who has checked who asks.</param>
    /// <param name="gymId">The gym.</param>
    /// <param name="actorId">The person.</param>
    /// <param name="since">The earliest time that counts.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The boulders' ids by section.</returns>
    public static async Task<ILookup<Guid, Guid>> StillGoneAsync(
        BlocwerkDbContext db, Guid gymId, Guid actorId, DateTimeOffset since, CancellationToken ct)
    {
        var entries = (await db.GymLog.AsNoTracking()
                .Where(e => e.GymId == gymId && e.ActorId == actorId && e.Type == GymLogType.BoulderArchived && e.Timestamp >= since)
                .Select(e => new { e.Details, e.Timestamp }).ToListAsync(ct))
            .Select(e => (Details: e.Details!, e.Timestamp)).ToHashSet();
        var gone = await db.Boulders.IgnoreQueryFilters().AsNoTracking()
            .Where(b => b.IsArchived && b.TakenDown == null && b.Wall.GymId == gymId && b.Wall.Kind == WallKind.Section && b.Wall.IsActive)
            .Select(b => new { b.Id, b.WallId, b.ArchivedAt }).ToListAsync(ct);
        return gone.Where(b => b.ArchivedAt is { } at && entries.Contains((Details(b.Id), at)))
            .OrderByDescending(b => b.ArchivedAt).ThenBy(b => b.Id)
            .ToLookup(b => b.WallId, b => b.Id);
    }

    private static string Details(Guid boulderId) => $"boulder {boulderId}";
}
