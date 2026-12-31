// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Grades;

/// <summary>
/// Whose vote on a grade counts, for points, counts and notices alike, and the same for every viewer: not the boulder's
/// setters (theirs is the set grade), not deleted, suspended or hidden accounts, and only with a log of that number of
/// laps, unless it was made from an old proposal. Somebody who has left the wall still counts: they climbed it. In a gym's
/// section only the people who run the gym are setters: a climber who added a boulder votes on it like anybody else. Where the
/// gym says only "at least" a grade, a try is not enough: the log has to be a send or a flash.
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

        var votes = db.GradeVotes.IgnoreQueryFilters().AsNoTracking().Where(v => boulderIds.Contains(v.BoulderId));
        return await ReadAsync(db, votes, undecidedOnly, ct);
    }

    /// <summary>As <see cref="CountedAsync"/> for every boulder of a wall.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="undecidedOnly">As there.</param>
    /// <param name="ct">Cancels the read.</param>
    public static Task<List<CountedGradeVote>> CountedOnWallAsync(
        BlocwerkDbContext db, Guid wallId, bool undecidedOnly, CancellationToken ct = default) =>
        ReadAsync(db, db.GradeVotes.IgnoreQueryFilters().AsNoTracking().Where(v => v.Boulder.WallId == wallId), undecidedOnly, ct);

    /// <summary>
    /// Locks the boulder's row until the transaction ends: votes, their withdrawal, decisions and changes in the form wait
    /// for each other. People go on logging climbs on it (NO KEY UPDATE).
    /// </summary>
    /// <param name="db">A context with a transaction.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="ct">Cancels the wait.</param>
    public static async Task LockBoulderAsync(BlocwerkDbContext db, Guid boulderId, CancellationToken ct = default)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Boulders\" WHERE \"Id\" = {0} FOR NO KEY UPDATE", [boulderId], ct);
        }

        // Every change of a boulder passes here: one of a deleted gym takes none, also from who waited for the delete.
        if (await db.Boulders.IgnoreQueryFilters().AnyAsync(
            b => b.Id == boulderId && db.Gyms.IgnoreQueryFilters().Any(g => g.Id == b.Wall.GymId && g.RemovedAt != null), ct))
        {
            throw new UnauthorizedAccessException(SectionBoulderService.NotAllowed);
        }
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
        var changed = Enumerable.Range(1, Math.Max(before.Length, after.Length))
            .Where(lap => !CountedGradeVote.SameGrade(before.ElementAtOrDefault(lap - 1), after.ElementAtOrDefault(lap - 1)))
            .ToList();
        if (changed.Count > 0)
        {
            await LockBoulderAsync(db, boulder.Id);
        }

        foreach (var lap in changed)
        {
            await SettleAsync(db, boulder.Id, lap);
            await GradeDisputeThreads.ResolveAsync(db, boulder.Id, lap, LapGrades.GradeFor(boulder.Grade, boulder.LapGrades, lap), decided: true);
        }
    }

    private static async Task<List<CountedGradeVote>> ReadAsync(
        BlocwerkDbContext db, IQueryable<GradeVote> votes, bool undecidedOnly, CancellationToken ct)
    {
        var hidden = db.HiddenAccountIds;
        if (undecidedOnly)
        {
            votes = votes.Where(v => db.GradeVotes.Any(o => o.BoulderId == v.BoulderId && o.Lap == v.Lap && !o.Settled));
        }

        var rows = await votes
            .Where(v => v.UserId != GhostUser.Id && v.User.DeletedAt == null && v.User.SuspendedAt == null && !hidden.Contains(v.UserId))
            .Where(v => (v.UserId != v.Boulder.CreatedByUserId
                    && !db.BoulderSetters.Any(s => s.BoulderId == v.BoulderId && s.UserId == v.UserId))
                || (v.Boulder.Wall.Kind == WallKind.Section
                    && !db.GymMembers.Any(m => m.GymId == v.Boulder.Wall.GymId && m.UserId == v.UserId)))
            .Select(v => new
            {
                Vote = v,
                v.Boulder.Grade,
                v.Boulder.LapGrades,
                v.Boulder.GradeLevelId,
                Laps = db.Attempts.Where(a => a.BoulderId == v.BoulderId && a.UserId == v.UserId).Select(a => new { a.Laps, a.Type }).ToList(),
                OpenTop = !v.Boulder.GradeIsExact && db.GymGradeLevels.Any(l => l.Id == v.Boulder.GradeLevelId && l.To == null),
            })
            .ToListAsync(ct);

        var levels = await LevelsAsync(db, rows.Select(r => r.Vote.LevelId).OfType<Guid>().Distinct().ToList(), ct);
        return rows
            .Where(r => r.Vote.Lap <= LapGrades.GradedLaps(r.LapGrades))
            .Where(r => (r.Vote.FromProposal && !r.OpenTop)
                || r.Laps.Any(l => (!r.OpenTop || l.Type != AttemptType.Attempt) && LapGrades.LapFor(r.LapGrades, l.Laps) == r.Vote.Lap))
            .Where(r => GradeScoring.GetScore(r.Vote.Grade, isFlash: false) > 0)
            .Select(r => Counted(r.Vote, LapGrades.GradeFor(r.Grade, r.LapGrades, r.Vote.Lap), levels, r.GradeLevelId) with { OpenTop = r.OpenTop })
            .ToList();
    }

    // Every level of the gyms these are of, also while their grades are off: switching off changes no points.
    // No read without a vote in one.
    private static async Task<List<GymGradeLevel>> LevelsAsync(BlocwerkDbContext db, List<Guid> voted, CancellationToken ct) =>
        voted.Count == 0
            ? []
            : await db.GymGradeLevels.IgnoreQueryFilters().AsNoTracking()
                .Where(l => db.GymGradeLevels.Any(o => o.GymId == l.GymId && voted.Contains(o.Id)))
                .ToListAsync(ct);

    private static CountedGradeVote Counted(GradeVote vote, string? setGrade, List<GymGradeLevel> levels, Guid? boulderLevel) => new(
        vote.Id,
        vote.BoulderId,
        vote.UserId,
        vote.Lap,
        GradeScale.FromLabel(vote.Grade, near: null) ?? vote.Grade,
        setGrade,
        !vote.Settled && CountedGradeVote.SameGrade(vote.Against, setGrade),
        vote.CreatedAt,
        vote.UpdatedAt,
        vote.LevelId,
        vote.LevelId is null ? null : GradeLevelRules.Neighbour(levels, boulderLevel, Side(vote.Grade, setGrade))?.CountsAs);

    private static int Side(string felt, string? setGrade) =>
        Math.Sign(GradeScoring.GetScore(felt, isFlash: false) - GradeScoring.GetScore(setGrade, isFlash: false));
}
