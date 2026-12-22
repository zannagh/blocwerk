// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The pseudonymous numbers: every tick (attempt, send, flash) and star rating on a copied boulder, credited to the
/// climber's pseudonym, with its type, stars and day (<see cref="DemoDates"/>) and nothing else: no notes, no session,
/// no device request. Occasional climbers get no profile of their own (<see cref="DemoClimbers"/>): their ticks fold
/// into the Ghost or stay behind, and their ratings stay behind. Hidden accounts' rows are left out by the context's own
/// filter, as they are for any viewer.
/// </summary>
internal static class DemoStatsCopy
{
    /// <summary>Adds the ticks and ratings of the copied boulders.</summary>
    /// <param name="db">The copy's context.</param>
    /// <param name="boulders">The source boulder id to demo boulder id map.</param>
    /// <param name="people">The copy's pseudonyms.</param>
    /// <param name="dates">The copy's times.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes once the rows are added.</returns>
    public static async Task AddAsync(
        BlocwerkDbContext db, Dictionary<Guid, Guid> boulders, DemoPseudonyms people, DemoDates dates, CancellationToken ct)
    {
        var ids = boulders.Keys.ToList();
        var attempts = await db.Attempts.AsNoTracking()
            .Where(a => ids.Contains(a.BoulderId))
            .OrderBy(a => a.Timestamp)
            .Select(a => new { a.BoulderId, a.UserId, a.Type, a.Laps, a.Timestamp, a.TimeIsWallClock })
            .ToListAsync(ct);
        var climbers = new DemoClimbers(attempts.Select(a => (a.UserId, a.Timestamp)));

        db.Attempts.AddRange(attempts
            .Select(a => (Row: a, By: climbers.TickBy(a.UserId, people)))
            .Where(a => a.By is not null)
            .Select(a => new Attempt
            {
                BoulderId = boulders[a.Row.BoulderId],
                UserId = a.By!.Value,
                Type = a.Row.Type,
                Laps = a.Row.Laps,
                Timestamp = dates.Blur(a.Row.Timestamp),
                TimeIsWallClock = a.Row.TimeIsWallClock,
            }));

        var ratings = await db.BoulderRatings.AsNoTracking()
            .Where(r => ids.Contains(r.BoulderId))
            .Select(r => new { r.BoulderId, r.UserId, r.Stars, r.CreatedAt, r.UpdatedAt })
            .ToListAsync(ct);
        db.BoulderRatings.AddRange(ratings
            .Select(r => (Row: r, By: climbers.RatingBy(r.UserId, people)))
            .Where(r => r.By is not null)
            .Select(r => new BoulderRating
            {
                BoulderId = boulders[r.Row.BoulderId],
                UserId = r.By!.Value,
                Stars = r.Row.Stars,
                CreatedAt = dates.Blur(r.Row.CreatedAt),
                UpdatedAt = dates.Blur(r.Row.UpdatedAt),
            }));
    }
}
