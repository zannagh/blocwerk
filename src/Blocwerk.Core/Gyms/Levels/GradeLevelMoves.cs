// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>Moving the counted grade of boulders when their level does, which is no new grade by the setters.</summary>
internal static class GradeLevelMoves
{
    /// <summary>The boulders of the gym's sections, tracked.</summary>
    public static IQueryable<Boulder> SectionBoulders(BlocwerkDbContext db, Guid gymId) =>
        db.Boulders.IgnoreQueryFilters().Where(b => db.Walls.IgnoreQueryFilters()
            .Any(w => w.Id == b.WallId && w.GymId == gymId && w.Kind == WallKind.Section));

    /// <summary>The gym's standing boulders that somebody voted on in a level, tracked: a change of the table is one of those votes too.</summary>
    public static Task<List<Boulder>> VotedInLevelsAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        SectionBoulders(db, gymId)
            .Where(b => !b.IsArchived && db.GradeVotes.Any(v => v.BoulderId == b.Id && v.LevelId != null))
            .ToListAsync(ct);

    /// <summary>
    /// Sets the new grades, in the caller's transaction, which holds the boulders' rows and read them after taking them. A vote
    /// is open only while the set grade is the one it was cast on, so the open ones move along, or every dispute would close
    /// without anybody saying so. A vote given in a level is worth what the level says now, about the boulder as it is now.
    /// </summary>
    /// <param name="db">The caller's context, with the changed levels and boulders tracked.</param>
    /// <param name="gymId">The gym.</param>
    /// <param name="moves">The boulders that get a grade.</param>
    /// <param name="voted">The boulders whose votes in levels follow, moved or not.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The boulders whose disputes may have ended by it, to be asked once it is stored.</returns>
    public static async Task<IReadOnlyList<Guid>> ApplyAsync(
        BlocwerkDbContext db, Guid gymId, IReadOnlyList<(Boulder Boulder, string Grade)> moves, IReadOnlyList<Boulder> voted, CancellationToken ct)
    {
        var moved = moves.Where(m => !CountedGradeVote.SameGrade(m.Boulder.Grade, m.Grade)).ToList();
        var ids = moved.Select(m => m.Boulder.Id).ToList();
        var touched = ids.Union(voted.Select(b => b.Id)).ToList();
        await LockVotesAsync(db, touched, ct);
        var votes = (await db.GradeVotes.IgnoreQueryFilters()
            .Where(v => touched.Contains(v.BoulderId) && (v.LevelId != null || (v.Lap == 1 && !v.Settled))).ToListAsync(ct)).ToLookup(v => v.BoulderId);
        var talks = (await db.GradeDiscussions.IgnoreQueryFilters()
            .Where(d => ids.Contains(d.BoulderId) && d.Lap == 1 && d.ResolvedAt == null).ToListAsync(ct)).ToLookup(d => d.BoulderId);
        // At an open top the set grade is no vote, so a vote naming it is somebody's own and stays.
        var open = await db.GymGradeLevels.AsNoTracking().Where(l => l.GymId == gymId && l.To == null).Select(l => l.Id).ToListAsync(ct);
        foreach (var (boulder, grade) in moved)
        {
            var openTop = !boulder.GradeIsExact && boulder.GradeLevelId is { } level && open.Contains(level);
            foreach (var vote in votes[boulder.Id].Where(v => v is { Lap: 1, Settled: false } && CountedGradeVote.SameGrade(v.Against, boulder.Grade)))
            {
                // Who agreed with the set grade by naming it still agrees with the one it moves to.
                if (!openTop && vote.LevelId is null && CountedGradeVote.SameGrade(vote.Grade, boulder.Grade))
                {
                    vote.Grade = grade;
                }

                vote.Against = grade;
            }

            foreach (var talk in talks[boulder.Id])
            {
                talk.SetGrade = grade;
            }

            boulder.Grade = grade;
        }

        await RegradeVotesAsync(db, gymId, voted, votes, ct);
        return touched;
    }

    private static async Task RegradeVotesAsync(
        BlocwerkDbContext db, Guid gymId, IReadOnlyList<Boulder> voted, ILookup<Guid, GradeVote> votes, CancellationToken ct)
    {
        // Tracked, so a table that is being saved is read as it will be.
        var levels = await db.GymGradeLevels.Where(l => l.GymId == gymId).ToDictionaryAsync(l => l.Id, ct);
        foreach (var boulder in voted)
        {
            foreach (var vote in votes[boulder.Id])
            {
                if (vote.LevelId is { } id && levels.TryGetValue(id, out var level))
                {
                    vote.Grade = GradeLevelRules.Felt(level, boulder.GradeLevelId, LapGrades.GradeFor(boulder.Grade, boulder.LapGrades, vote.Lap));
                }
            }
        }
    }

    // Held until the caller's transaction ends: a vote that is being deleted is gone before it is read, or goes afterwards.
    private static async Task LockVotesAsync(BlocwerkDbContext db, List<Guid> boulderIds, CancellationToken ct)
    {
        if (db.Database.IsNpgsql() && boulderIds.Count > 0)
        {
            await db.Database.ExecuteSqlRawAsync(
                "SELECT 1 FROM \"GradeVotes\" WHERE \"BoulderId\" = ANY({0}) ORDER BY \"Id\" FOR UPDATE", [boulderIds.ToArray()], ct);
        }
    }

    /// <summary>The changes in words of the preview: how many from which grade to which.</summary>
    public static IReadOnlyList<GradeLevelChange> Summed(IEnumerable<(Boulder Boulder, string Grade)> moves) =>
        moves.Where(m => m.Boulder.Grade is not null && !CountedGradeVote.SameGrade(m.Boulder.Grade, m.Grade))
            .GroupBy(m => (From: m.Boulder.Grade!, m.Grade))
            .Select(g => new GradeLevelChange(g.Key.From, g.Key.Grade, g.Count()))
            .OrderBy(c => c.From, StringComparer.Ordinal)
            .ToList();
}
