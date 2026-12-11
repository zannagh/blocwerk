// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The pseudonymous numbers: every tick (attempt, send, flash) and star rating on a copied boulder, credited to the
/// climber's pseudonym, with its type, stars and day (<see cref="DemoDates"/>) and nothing else: no notes, no session,
/// no device request. A climber with fewer than <see cref="MinTicks"/> ticks on the copied boulders is not given a
/// profile of their own, as a handful of ticks can point at one person: their ticks go to the Ghost and their ratings
/// stay behind. Hidden accounts' rows are left out by the context's own filter, as they are for any viewer.
/// </summary>
internal static class DemoStatsCopy
{
    /// <summary>The fewest ticks on the copied boulders a climber needs to come over under a pseudonym.</summary>
    public const int MinTicks = 5;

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
            .Select(a => new { a.BoulderId, a.UserId, a.Type, a.Timestamp })
            .ToListAsync(ct);
        var regulars = attempts.GroupBy(a => a.UserId).Where(g => g.Count() >= MinTicks).Select(g => g.Key).ToHashSet();
        Guid Credit(Guid userId) => regulars.Contains(userId) ? people.For(userId) : GhostUser.Id;

        db.Attempts.AddRange(attempts.Select(a => new Attempt
        {
            BoulderId = boulders[a.BoulderId],
            UserId = Credit(a.UserId),
            Type = a.Type,
            Timestamp = dates.Blur(a.Timestamp),
        }));

        var ratings = await db.BoulderRatings.AsNoTracking()
            .Where(r => ids.Contains(r.BoulderId))
            .Select(r => new { r.BoulderId, r.UserId, r.Stars, r.CreatedAt, r.UpdatedAt })
            .ToListAsync(ct);

        // A rating is one per person and boulder: the Ghost, which hidden accounts and occasional climbers fold into,
        // would rate many times, so it keeps none.
        db.BoulderRatings.AddRange(ratings
            .Select(r => (Row: r, UserId: Credit(r.UserId)))
            .Where(r => r.UserId != GhostUser.Id)
            .Select(r => new BoulderRating
            {
                BoulderId = boulders[r.Row.BoulderId],
                UserId = r.UserId,
                Stars = r.Row.Stars,
                CreatedAt = dates.Blur(r.Row.CreatedAt),
                UpdatedAt = dates.Blur(r.Row.UpdatedAt),
            }));
    }
}
