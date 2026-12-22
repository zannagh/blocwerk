// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Grades;

/// <summary>
/// Whose vote on a grade counts, for points, counts and notices alike, and the same for every viewer: not the boulder's
/// setters (theirs is the set grade), not deleted, suspended or hidden accounts, and only with a log of that number of
/// laps, unless it was made from an old proposal. Somebody who has left the wall still counts: they climbed it.
/// </summary>
internal static class GradeVoteQuery
{
    /// <summary>The votes on <paramref name="boulderIds"/> that count.</summary>
    /// <param name="db">Any context; its filters are ignored, so the answer does not depend on who asks.</param>
    /// <param name="boulderIds">The boulders.</param>
    /// <param name="undecidedOnly">Only boulders and laps that still have an unsettled vote: enough to know the points.</param>
    /// <param name="ct">Cancels the read.</param>
    public static async Task<List<CountedGradeVote>> CountedAsync(
        BlocwerkDbContext db,
        IReadOnlyCollection<Guid> boulderIds,
        bool undecidedOnly = false,
        CancellationToken ct = default)
    {
        if (boulderIds.Count == 0)
        {
            return [];
        }

        var hidden = db.HiddenAccountIds;
        var votes = db.GradeVotes.IgnoreQueryFilters().AsNoTracking().Where(v => boulderIds.Contains(v.BoulderId));
        if (undecidedOnly)
        {
            votes = votes.Where(v => db.GradeVotes.Any(o => o.BoulderId == v.BoulderId && o.Lap == v.Lap && !o.Settled));
        }

        var rows = await votes
            .Where(v => v.UserId != GhostUser.Id && v.User.DeletedAt == null && v.User.SuspendedAt == null && !hidden.Contains(v.UserId))
            .Where(v => v.UserId != v.Boulder.CreatedByUserId
                && !db.BoulderSetters.Any(s => s.BoulderId == v.BoulderId && s.UserId == v.UserId))
            .Select(v => new
            {
                Vote = v,
                v.Boulder.Grade,
                v.Boulder.LapGrades,
                Laps = db.Attempts.Where(a => a.BoulderId == v.BoulderId && a.UserId == v.UserId).Select(a => a.Laps).ToList(),
            })
            .ToListAsync(ct);

        return rows
            .Where(r => r.Vote.Lap <= LapGrades.GradedLaps(r.LapGrades))
            .Where(r => r.Vote.FromProposal || r.Laps.Any(l => LapGrades.LapFor(r.LapGrades, l) == r.Vote.Lap))
            .Where(r => GradeScoring.GetScore(r.Vote.Grade, isFlash: false) > 0)
            .Select(r => Counted(r.Vote, LapGrades.GradeFor(r.Grade, r.LapGrades, r.Vote.Lap)))
            .ToList();
    }

    /// <summary>
    /// Marks every vote on a boulder's grade as decided, those that do not count included. Tracked, saved with the change of
    /// the grade.
    /// </summary>
    /// <param name="db">The context the grade is changed in.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="ct">Cancels the read.</param>
    public static async Task SettleAsync(BlocwerkDbContext db, Guid boulderId, int lap, CancellationToken ct = default)
    {
        var open = await db.GradeVotes.IgnoreQueryFilters()
            .Where(v => v.BoulderId == boulderId && v.Lap == lap && !v.Settled)
            .ToListAsync(ct);
        foreach (var vote in open)
        {
            vote.Settled = true;
        }
    }

    /// <summary>As <see cref="SettleAsync"/> for every number of laps whose grade the setters have just changed, added or removed.</summary>
    /// <param name="db">The context the grades are changed in.</param>
    /// <param name="boulder">The boulder with its new grades.</param>
    /// <param name="grade">Its grade before.</param>
    /// <param name="lapGrades">Its lap grades before.</param>
    public static async Task SettleChangedAsync(BlocwerkDbContext db, Boulder boulder, string? grade, IReadOnlyList<string>? lapGrades)
    {
        string?[] before = [grade, .. lapGrades ?? []];
        string?[] after = [boulder.Grade, .. boulder.LapGrades ?? []];
        for (var lap = 1; lap <= Math.Max(before.Length, after.Length); lap++)
        {
            if (!CountedGradeVote.SameGrade(before.ElementAtOrDefault(lap - 1), after.ElementAtOrDefault(lap - 1)))
            {
                await SettleAsync(db, boulder.Id, lap);
            }
        }
    }

    private static CountedGradeVote Counted(GradeVote vote, string? setGrade) => new(
        vote.Id,
        vote.BoulderId,
        vote.UserId,
        vote.Lap,
        GradeScale.FromLabel(vote.Grade, near: null) ?? vote.Grade,
        setGrade,
        !vote.Settled && CountedGradeVote.SameGrade(vote.Against, setGrade),
        vote.CreatedAt,
        vote.UpdatedAt);
}
