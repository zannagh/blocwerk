// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>Moving the counted grade of boulders when their level does, which is no new grade by the setters.</summary>
internal static class GradeLevelMoves
{
    /// <summary>The boulders of the gym's sections, tracked.</summary>
    public static IQueryable<Boulder> SectionBoulders(BlocwerkDbContext db, Guid gymId) =>
        db.Boulders.IgnoreQueryFilters().Where(b => db.Walls.IgnoreQueryFilters()
            .Any(w => w.Id == b.WallId && w.GymId == gymId && w.Kind == WallKind.Section));

    /// <summary>
    /// Sets the new grades, in the caller's transaction, which holds the boulders' rows and read them after taking them. A vote
    /// is open only while the set grade is the one it was cast on, so the open ones move along, or every dispute would close
    /// without anybody saying so.
    /// </summary>
    public static async Task ApplyAsync(BlocwerkDbContext db, IReadOnlyList<(Boulder Boulder, string Grade)> moves, CancellationToken ct)
    {
        var moved = moves.Where(m => !CountedGradeVote.SameGrade(m.Boulder.Grade, m.Grade)).ToList();
        var ids = moved.Select(m => m.Boulder.Id).ToList();
        await LockVotesAsync(db, ids, ct);
        var votes = (await db.GradeVotes.IgnoreQueryFilters().Where(v => ids.Contains(v.BoulderId) && v.Lap == 1 && !v.Settled).ToListAsync(ct))
            .ToLookup(v => v.BoulderId);
        var talks = (await db.GradeDiscussions.IgnoreQueryFilters()
            .Where(d => ids.Contains(d.BoulderId) && d.Lap == 1 && d.ResolvedAt == null).ToListAsync(ct)).ToLookup(d => d.BoulderId);
        foreach (var (boulder, grade) in moved)
        {
            foreach (var vote in votes[boulder.Id].Where(v => CountedGradeVote.SameGrade(v.Against, boulder.Grade)))
            {
                vote.Against = grade;
            }

            foreach (var talk in talks[boulder.Id])
            {
                talk.SetGrade = grade;
            }

            boulder.Grade = grade;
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
