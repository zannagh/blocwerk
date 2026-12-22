// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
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
}
