// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <content>The board of a public wall for its visitors.</content>
public partial class ProgressionService
{
    /// <summary>
    /// The scores of <paramref name="userIds"/> on a wall, scored as the members' board is, from climbs that were
    /// done and entered before the last midnight (UTC): a visitor who is watching must not learn from a moving score who is at the wall right now. Without
    /// drafts, and without anybody who has sent nothing, so that the rows do not count the members. No volume, no names.
    /// A disputed grade counts as set: a vote of today would move the score today, and votes are for members.
    /// </summary>
    /// <param name="db">An ordinary context; the caller has decided that visitors see the board.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="userIds">The people a visitor is shown.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The rows, in no order.</returns>
    internal static async Task<IReadOnlyList<WallLeaderboardEntry>> VisitorBoardAsync(
        BlocwerkDbContext db, Guid wallId, IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var today = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero);
        var cutoff = today.AddDays(-RatingWindowDays);
        var attempts = await db.Attempts.AsNoTracking()
            .Where(a => a.Boulder.WallId == wallId && !a.Boulder.IsDraft && a.Timestamp < today && userIds.Contains(a.UserId))
            .Where(a => a.Type == AttemptType.Send || a.Type == AttemptType.Flash)

            // A climb of yesterday that is entered today would move the score today.
            .Where(a => !db.ActivityLog.Any(l => l.AttemptId == a.Id && l.Timestamp >= today))

            // Only what the scoring reads: anybody can load the page, and a wall can have many thousand climbs.
            .Select(a => new { a.UserId, a.BoulderId, a.Type, a.Laps, a.Timestamp, a.Boulder.Grade, a.Boulder.LapGrades })
            .ToListAsync(ct);
        return attempts.GroupBy(a => a.UserId)
            .Select(g =>
            {
                var mine = g.Select(a => new Attempt
                {
                    BoulderId = a.BoulderId, Type = a.Type, Laps = a.Laps, Timestamp = a.Timestamp,
                    Boulder = new Boulder { Name = string.Empty, Grade = a.Grade, LapGrades = a.LapGrades },
                }).ToList();
                var (grade, hardest) = HardestSend(mine);
                var score = (int)Math.Round(CalculateBoulderScore(mine.Where(a => a.Timestamp >= cutoff).ToList(), GradeDisputes.None));
                return new WallLeaderboardEntry(g.Key, string.Empty, false, grade, hardest, score, 0);
            })
            .Where(e => e.HardestSendScore > 0)
            .ToList();
    }
}
