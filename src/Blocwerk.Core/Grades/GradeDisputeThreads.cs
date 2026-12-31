// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;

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
            await ResolveAsync(db, boulder.Id, lap, setGrade, decided: false, ct);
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
    /// <param name="decided">Whether somebody decided (setters, or the grade changed in the form); false where the votes simply no longer disagree.</param>
    /// <param name="ct">Cancels the read.</param>
    public static async Task ResolveAsync(BlocwerkDbContext db, Guid boulderId, int lap, string? grade, bool decided, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var open = await db.GradeDiscussions.Where(d => d.BoulderId == boulderId && d.Lap == lap && d.ResolvedAt == null).ToListAsync(ct);
        foreach (var dispute in open)
        {
            (dispute.ResolvedAt, dispute.ResolvedGrade, dispute.Decided) = (now, grade, decided);
        }
    }

    /// <summary>
    /// Closes the open discussions on these boulders whose grade is not disputed any more. A dispute ends by more than the
    /// setters' decision: a vote stops counting when its voter is erased, suspended or barred, or takes back the log it
    /// needed. The close is a bulk update at once, a system write: it neither needs the caller to save nor passes the guard of a section, and it leaves what the caller has pending alone. The votes that stopped counting must be stored when this is called.
    /// </summary>
    /// <param name="db">The context.</param>
    /// <param name="boulderIds">The boulders where a vote may have stopped counting.</param>
    /// <param name="ct">Cancels the read.</param>
    public static async Task LapseAsync(BlocwerkDbContext db, IReadOnlyCollection<Guid> boulderIds, CancellationToken ct = default)
    {
        var open = boulderIds.Count == 0
            ? []
            : await db.GradeDiscussions.AsNoTracking().Where(d => boulderIds.Contains(d.BoulderId) && d.ResolvedAt == null).ToListAsync(ct);
        if (open.Count == 0)
        {
            return;
        }

        var ids = open.Select(d => d.BoulderId).Distinct().ToList();
        var counted = await GradeVoteQuery.CountedAsync(db, ids, ct: ct);
        var boulders = await db.Boulders.AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var discussion in open)
        {
            var boulder = boulders[discussion.BoulderId];
            var setGrade = LapGrades.GradeFor(boulder.Grade, boulder.LapGrades, discussion.Lap);
            var votes = counted.Where(v => v.BoulderId == discussion.BoulderId && v.Lap == discussion.Lap).ToList();
            if (!new GradeVoteTally(setGrade, votes).IsDisputed)
            {
                await CloseLapsedAsync(db, discussion, boulder.WallId, setGrade, now, ct);
            }
        }
    }

    // A system write, past the guard of a section: it is housekeeping, no change of the person acting, and it neither
    // flushes what that person has pending nor needs a save of its own. It tells the feed itself, naming nobody.
    private static Task<int> CloseLapsedAsync(
        BlocwerkDbContext db, GradeDiscussion discussion, Guid wallId, string? setGrade, DateTimeOffset now, CancellationToken ct)
    {
        var row = new WallChange
        {
            WallId = wallId,
            BoulderId = discussion.BoulderId,
            Kind = FeedKinds.DiscussionChanged,
            EntityId = discussion.Id,
            Audience = FeedAudience.Members,
            SchemaVersion = FeedSchema.PayloadVersion,
        };
        return FeedBulkWrite.RunAsync(
            db,
            "grade discussion lapse",
            () => db.GradeDiscussions.Where(d => d.Id == discussion.Id && d.ResolvedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.ResolvedAt, now).SetProperty(d => d.ResolvedGrade, setGrade), ct),
            closed => closed > 0 ? [row] : [],
            db.GetService<ILoggerFactory>().CreateLogger(typeof(GradeDisputeThreads)),
            ct);
    }

    /// <summary>As <see cref="LapseAsync(BlocwerkDbContext,IReadOnlyCollection{Guid}, CancellationToken)"/>, in a context of its own that has no person, for a caller whose own context is not at hand or whose person may be barred from the section.</summary>
    /// <param name="contexts">The database.</param>
    /// <param name="boulderIds">The boulders.</param>
    /// <param name="ct">Cancels the work.</param>
    public static async Task LapseAsync(IDbContextFactory<BlocwerkDbContext> contexts, IReadOnlyCollection<Guid> boulderIds, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await LapseAsync(db, boulderIds, ct);
    }
}
