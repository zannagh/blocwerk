// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Grades;

/// <summary>Reading the votes for one person, and the setters' decision.</summary>
public sealed partial class GradeVoteService
{
    /// <summary>The refusal to a decision on a grade that is not disputed any more.</summary>
    public const string DecidedMessage = "Somebody has decided this grade already.";

    /// <inheritdoc/>
    public async Task DecideAsync(Guid boulderId, GradeDecision decision, CancellationToken ct = default)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await OpenAsync(user, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var boulder = await LockedAsync(db, boulderId, decision.Lap, ct);
        await GymClimberAccess.OpenForBoulderAsync(db, boulderId, user.Id, SectionAccess.TakePart, ct);
        var tally = Tally(boulder, decision.Lap, await GradeVoteQuery.CountedAsync(db, [boulderId], ct: ct));
        var moveTo = decision.MoveTo is null ? null : await ReadGradeAsync(db, boulder, decision.MoveTo, tally.SetGrade);
        var others = tally.Votes.Where(v => v.Disagrees && v.UserId != user.Id && (moveTo is null || v.Grade == moveTo));
        if (!await GradeDeciders.MayDecideAsync(db, boulder.WallId, boulderId, user.Id, others.Any()))
        {
            logger.LogWarning("Grade decision denied: user {UserId}, boulder {BoulderId}", user.Id, boulderId);
            throw new UserFacingException(BoulderService.GradeDecisionMessage);
        }

        if (decision.OnlyWhileDisputed && !tally.Votes.Any(v => v.Disagrees))
        {
            throw new UserFacingException(DecidedMessage);
        }

        EnsureSeen(decision.Seen, tally.SetGrade);
        if (decision.Seen?.Votes is { } seen && !tally.Counts().ToDictionary(c => c.Grade, c => c.Count).OrderBy(c => c.Key).SequenceEqual(seen.OrderBy(c => c.Key)))
        {
            throw new UserFacingException(ChangedMessage);
        }

        if (moveTo is not null && !CountedGradeVote.SameGrade(moveTo, tally.SetGrade))
        {
            Move(boulder, decision.Lap, moveTo);
            if (decision.Lap == 1)
            {
                await SectionGrading.DecidedAsync(db, boulder, ct);
            }
        }

        await GradeVoteQuery.SettleAsync(db, boulderId, decision.Lap, ct);
        await GradeDisputeThreads.ResolveAsync(db, boulderId, decision.Lap, LapGrades.GradeFor(boulder.Grade, boulder.LapGrades, decision.Lap), decided: true, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Grade of boulder {BoulderId}, lap {Lap}, decided by {UserId}", boulderId, decision.Lap, user.Id);
    }

    private static void Move(Boulder boulder, int lap, string grade)
    {
        if (lap == 1)
        {
            boulder.Grade = grade;
            return;
        }

        var laps = boulder.LapGrades!.ToList();
        laps[lap - 2] = grade;
        boulder.LapGrades = laps;
    }

    private static GradeVoteTally Tally(Boulder boulder, int lap, IEnumerable<CountedGradeVote> votes) =>
        new(LapGrades.GradeFor(boulder.Grade, boulder.LapGrades, lap), votes.Where(v => v.Lap == lap).ToList());

    private static GradeAverage Average(GradeVoteTally tally, bool font, bool inBetween)
    {
        var countsAs = tally.CountsAs(inBetween);
        return new GradeAverage(
            GradeScale.Display(countsAs ?? tally.SetGrade!, font),
            tally.Score(isFlash: false),
            countsAs);
    }

    private static async Task<IReadOnlyList<GradeVoteBlock>> BlocksAsync(
        BlocwerkDbContext db, Boulder boulder, User user, GradeVoteAccess.Standing standing, bool marked, CancellationToken ct)
    {
        var counted = await GradeVoteQuery.CountedAsync(db, [boulder.Id], ct: ct);
        var own = await db.GradeVotes.AsNoTracking().Where(v => v.BoulderId == boulder.Id && v.UserId == user.Id)
            .ToDictionaryAsync(v => v.Lap, ct);
        var levels = standing.InSection ? await SectionGrading.LoadForWallAsync(db, boulder.WallId, ct) : null;
        var openTop = await SectionGrading.IsOpenTopAsync(db, boulder, ct);
        var logged = standing.MayWrite && !await IsCreditedAsync(db, boulder, user.Id, ct) ? await LoggedLapsAsync(db, boulder, user.Id, openTop, ct) : [];
        var decidesAlways = await GradeDeciders.MayDecideAsync(db, boulder.WallId, boulder.Id, user.Id, othersDisagree: false);
        var decidesOnOthers = decidesAlways || await GradeDeciders.MayDecideAsync(db, boulder.WallId, boulder.Id, user.Id, othersDisagree: true);

        var inBetween = await db.Walls.Where(Wall.TakesInBetweenGrades).AnyAsync(w => w.Id == boulder.WallId, ct);
        var font = user.PreferFontGrades;
        GradeLabel? Label(string? grade) => grade is null ? null : new GradeLabel(grade, GradeScale.Display(grade, font));
        return Enumerable.Range(1, LapGrades.GradedLaps(boulder.LapGrades)).Select(lap =>
        {
            var tally = Tally(boulder, lap, counted);
            return new GradeVoteBlock(
                lap,
                tally.SetGrade,
                Label(tally.SetGrade)?.Label,
                tally.IsDisputed,
                tally.Counts().Select(c => new GradeVoteCount(c.Grade, GradeScale.Display(c.Grade, font), c.Count)).ToList(),
                Label(tally.Leading().FirstOrDefault()?.Grade),
                Label(own.GetValueOrDefault(lap)?.Grade),
                Label(GradeScale.Below(tally.SetGrade, font, inBetween)),
                Label(GradeScale.Above(tally.SetGrade, font, inBetween)),
                logged.Contains(lap),
                decidesAlways || (decidesOnOthers && tally.Votes.Any(v => v.Disagrees && v.UserId != user.Id)),
                marked && tally.IsDisputed ? Average(tally, font, inBetween) : null,
                levels is null ? null : LevelVotes(levels, boulder, tally, own.GetValueOrDefault(lap)),
                openTop);
        }).ToList();
    }
}
