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
    /// Sets the new grades, in the caller's transaction. A vote is open only while the set grade is the one it was cast on, so
    /// the open ones move along, or every dispute would close without anybody saying so.
    /// </summary>
    public static async Task ApplyAsync(BlocwerkDbContext db, IReadOnlyList<(Boulder Boulder, string Grade)> moves, CancellationToken ct)
    {
        var moved = moves.Where(m => !CountedGradeVote.SameGrade(m.Boulder.Grade, m.Grade)).OrderBy(m => m.Boulder.Id).ToList();
        foreach (var (boulder, grade) in moved)
        {
            await GradeVoteQuery.LockBoulderAsync(db, boulder.Id, ct);
            var before = boulder.Grade;
            boulder.Grade = grade;

            var votes = await db.GradeVotes.IgnoreQueryFilters().Where(v => v.BoulderId == boulder.Id && v.Lap == 1 && !v.Settled).ToListAsync(ct);
            foreach (var vote in votes.Where(v => CountedGradeVote.SameGrade(v.Against, before)))
            {
                vote.Against = grade;
            }

            var talks = await db.GradeDiscussions.IgnoreQueryFilters()
                .Where(d => d.BoulderId == boulder.Id && d.Lap == 1 && d.ResolvedAt == null).ToListAsync(ct);
            talks.ForEach(d => d.SetGrade = grade);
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
