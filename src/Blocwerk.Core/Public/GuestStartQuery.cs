// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>Reads the moment stored in <see cref="GuestContentStart"/>.</summary>
public static class GuestStartQuery
{
    /// <summary>The moment, or the end of time when none is stored: then nothing that depends on it is shown.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The moment.</returns>
    public static async Task<DateTimeOffset> ReadAsync(BlocwerkDbContext db, CancellationToken ct) =>
        await db.GuestContentStarts.AsNoTracking().Where(s => s.Id == GuestContentStart.SingletonId)
            .Select(s => (DateTimeOffset?)s.CommentsFrom).FirstOrDefaultAsync(ct) ?? DateTimeOffset.MaxValue;

    /// <summary>
    /// From when on comments of people who do not share are shown on one wall: the stored moment, or when the wall was last
    /// made public if that is later. What was written while it was private stays with the members, who were told so.
    /// </summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The moment.</returns>
    public static async Task<DateTimeOffset> ForCommentsAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var start = await ReadAsync(db, ct);
        var opened = await db.ActivityLog.AsNoTracking()
            .Where(a => a.WallId == wallId && a.Type == ActivityType.WallMadePublic)
            .OrderByDescending(a => a.Timestamp).Select(a => (DateTimeOffset?)a.Timestamp).FirstOrDefaultAsync(ct);
        return opened > start ? opened.Value : start;
    }
}
