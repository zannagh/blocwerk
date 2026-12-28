// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Grades;

/// <summary>Opens and closes the discussion of a disputed grade. Tracked changes: the caller saves them with its own.</summary>
internal static class GradeDisputeThreads
{
    /// <summary>Makes sure a discussion is open for a grade that is disputed, and none for one that no longer is.</summary>
    /// <param name="db">A context with the boulder's votes saved.</param>
    /// <param name="boulder">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="ct">Cancels the read.</param>
    public static async Task SyncAsync(BlocwerkDbContext db, Boulder boulder, int lap, CancellationToken ct)
    {
        var votes = (await GradeVoteQuery.CountedAsync(db, [boulder.Id], ct: ct)).Where(v => v.Lap == lap).ToList();
        var setGrade = LapGrades.GradeFor(boulder.Grade, boulder.LapGrades, lap);
        if (new GradeVoteTally(setGrade, votes).IsDisputed)
        {
            await OpenAsync(db, boulder.Id, lap, setGrade, ct);
        }
        else
        {
            await ResolveAsync(db, boulder.Id, lap, setGrade, ct);
        }
    }

    /// <summary>Opens the discussion unless one is open already.</summary>
    /// <param name="db">The context.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="setGrade">The set grade now.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The open discussion, tracked.</returns>
    public static async Task<GradeDiscussion> OpenAsync(BlocwerkDbContext db, Guid boulderId, int lap, string? setGrade, CancellationToken ct)
    {
        var open = await db.GradeDiscussions.FirstOrDefaultAsync(d => d.BoulderId == boulderId && d.Lap == lap && d.ResolvedAt == null, ct);
        if (open is not null)
        {
            return open;
        }

        var opened = new GradeDiscussion { BoulderId = boulderId, Lap = lap, SetGrade = setGrade };
        db.GradeDiscussions.Add(opened);
        return opened;
    }

    /// <summary>Closes the open discussion, if there is one: it leaves the view and stays as history.</summary>
    /// <param name="db">The context.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="grade">The set grade after the decision.</param>
    /// <param name="ct">Cancels the read.</param>
    public static async Task ResolveAsync(BlocwerkDbContext db, Guid boulderId, int lap, string? grade, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var open = await db.GradeDiscussions.Where(d => d.BoulderId == boulderId && d.Lap == lap && d.ResolvedAt == null).ToListAsync(ct);
        foreach (var dispute in open)
        {
            (dispute.ResolvedAt, dispute.ResolvedGrade) = (now, grade);
        }
    }
}
