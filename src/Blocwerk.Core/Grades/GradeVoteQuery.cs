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
