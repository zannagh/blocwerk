// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The pseudonymous numbers: every tick (attempt, send, flash) and star rating on a copied boulder, credited to the
/// climber's pseudonym, with its type, stars and time and nothing else: no notes, no session, no device request.
/// Hidden accounts' rows are left out by the context's own filter, as they are for any viewer.
/// </summary>
internal static class DemoStatsCopy
{
    /// <summary>Adds the ticks and ratings of the copied boulders.</summary>
    /// <param name="db">The copy's context.</param>
    /// <param name="boulders">The source boulder id to demo boulder id map.</param>
    /// <param name="people">The copy's pseudonyms.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes once the rows are added.</returns>
    public static async Task AddAsync(
        BlocwerkDbContext db, Dictionary<Guid, Guid> boulders, DemoPseudonyms people, CancellationToken ct)
    {
        var ids = boulders.Keys.ToList();
        var attempts = await db.Attempts.AsNoTracking()
            .Where(a => ids.Contains(a.BoulderId))
            .OrderBy(a => a.Timestamp)
            .Select(a => new { a.BoulderId, a.UserId, a.Type, a.Timestamp })
            .ToListAsync(ct);
        db.Attempts.AddRange(attempts.Select(a => new Attempt
        {
            BoulderId = boulders[a.BoulderId],
            UserId = people.For(a.UserId),
            Type = a.Type,
            Timestamp = a.Timestamp,
        }));

        var ratings = await db.BoulderRatings.AsNoTracking()
            .Where(r => ids.Contains(r.BoulderId))
            .Select(r => new { r.BoulderId, r.UserId, r.Stars, r.CreatedAt, r.UpdatedAt })
            .ToListAsync(ct);

        // A rating is one per person and boulder: the Ghost, which hidden accounts fold into, would rate twice, so it keeps none.
        db.BoulderRatings.AddRange(ratings
            .Select(r => (Row: r, UserId: people.For(r.UserId)))
            .Where(r => r.UserId != Helpers.GhostUser.Id)
            .Select(r => new BoulderRating
            {
                BoulderId = boulders[r.Row.BoulderId],
                UserId = r.UserId,
                Stars = r.Row.Stars,
                CreatedAt = r.Row.CreatedAt,
                UpdatedAt = r.Row.UpdatedAt,
            }));
    }
}
