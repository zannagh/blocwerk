// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class ProgressionService
{
    /// <summary>
    /// The demo wall's leaderboard for anybody reading it: the demo has no members, so its board is its made-up climbers,
    /// each with the hardest send and score of their copied ticks, scored as the members' board is. The Ghost, which
    /// stands for nobody, is not on it, and nobody has an avatar or volume. Empty for any wall that is not the demo.
    /// </summary>
    /// <param name="wallId">The demo wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The board, best score first.</returns>
    public async Task<IReadOnlyList<WallLeaderboardEntry>> GetDemoLeaderboardAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        if (!await DemoWallGuard.IsDemoAsync(db, wallId, ct))
        {
            return [];
        }

        var attempts = await db.Attempts.AsNoTracking()
            .Include(a => a.Boulder)
            .Where(a => a.Boulder.WallId == wallId && a.UserId != GhostUser.Id)
            .ToListAsync(ct);
        var ids = attempts.Select(a => a.UserId).Distinct().ToList();
        var names = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var disputes = await GradeDisputes.LoadAsync(db, attempts);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-RatingWindowDays);
        return attempts.GroupBy(a => a.UserId)
            .Select(g =>
            {
                var mine = g.ToList();
                var (grade, hardest) = HardestSend(mine);
                var score = (int)Math.Round(CalculateBoulderScore(mine.Where(a => a.Timestamp >= cutoff).ToList(), disputes));
                return new WallLeaderboardEntry(g.Key, names.GetValueOrDefault(g.Key) ?? "Climber", false, grade, hardest, score, 0);
            })
            .OrderByDescending(e => e.Score)
            .ThenByDescending(e => e.HardestSendScore)
            .ThenBy(e => e.DisplayName, StringComparer.Ordinal)
            .ToList();
    }
}
