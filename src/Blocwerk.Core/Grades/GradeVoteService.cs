// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Grades;

/// <inheritdoc cref="IGradeVoteService"/>
/// <param name="contexts">The database.</param>
/// <param name="currentUser">Who asks.</param>
/// <param name="logger">The log.</param>
/// <param name="push">Tells the setters; null in hosts without notices.</param>
public sealed partial class GradeVoteService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger logger,
    IPushNotificationService? push = null) : IGradeVoteService
{
    /// <summary>The refusal of a vote by somebody who has not logged the boulder.</summary>
    public const string NeedsLogMessage = "Log this boulder first, then say what it felt like.";

    /// <summary>The refusal of a vote by somebody who only tried a boulder of which the gym says "at least" a grade.</summary>
    public const string NeedsSendMessage = "Climb this boulder first, then say what it felt like.";

    /// <summary>The refusal of a vote by one of the boulder's setters.</summary>
    public const string SetterMessage = "You set this boulder, so its grade is already yours.";

    /// <summary>The refusal when the set grade or the votes are no longer what the person saw.</summary>
    public const string ChangedMessage = "The grade or the votes changed meanwhile. Take another look.";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<GradeVoteBlock>> GetAsync(Guid boulderId, CancellationToken ct = default)
    {
        if (await KioskBylines.UserOrNullAsync(currentUser) is not { } user)
        {
            return [];
        }

        await using var db = await OpenAsync(user, ct);
        var boulder = await db.Boulders.AsNoTracking().FirstOrDefaultAsync(b => b.Id == boulderId, ct);
        if (boulder is null)
        {
            return [];
        }

        if (await GradeVoteAccess.OpenAsync(db, boulder, user.Id, ct) is not { } standing)
        {
            return [];
        }

        // A read-only guest reads the votes, but is shown no mark and no average.
        var marked = standing.InSection || await GradeDeciders.SeesMarksAsync(db, boulder.WallId, user.Id, ct);
        return await BlocksAsync(db, boulder, user, standing, marked, ct);
    }

    /// <inheritdoc/>
    public Task<GradeVote> CastAsync(Guid boulderId, int lap, string grade, GradeSeen? seen, CancellationToken ct = default) =>
        SaveVoteAsync(boulderId, lap, seen, async (db, boulder, setGrade) => (await ReadGradeAsync(db, boulder, grade, setGrade), null), ct);

    /// <inheritdoc/>
    public async Task WithdrawAsync(Guid boulderId, int lap, CancellationToken ct = default)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await OpenAsync(user, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // A decision that has read this vote must not find it gone when it saves.
        await GradeVoteQuery.LockBoulderAsync(db, boulderId, ct);
        var own = await db.GradeVotes.FirstOrDefaultAsync(v => v.BoulderId == boulderId && v.UserId == user.Id && v.Lap == lap, ct);
        if (own is not null)
        {
            db.GradeVotes.Remove(own);
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);

        // Housekeeping, in a context of its own: somebody barred from the section may take their vote back, but writes no discussion.
        if (own is not null)
        {
            await GradeDisputeThreads.LapseAsync(contexts, [boulderId], ct);
        }
    }

    // Somebody taken off the wall while the page was open reads why. The guard itself keeps its plain type: the offline
    // queue's endpoints answer any UserFacingException with 400, and this refusal with 403 or 404.
    private static async Task EnsureMemberAsync(BlocwerkDbContext db, Guid boulderId, Guid userId)
    {
        try
        {
            await BoulderMemberGuard.EnsureMemberAsync(db, boulderId, userId);
        }
        catch (InvalidOperationException ex) when (ex.Message is BoulderMemberGuard.NotAMember or GymClimberAccess.NotNow)
        {
            throw new UserFacingException(ex.Message, ex);
        }
    }

    private static async Task EnsureMayVoteAsync(BlocwerkDbContext db, Boulder boulder, int lap, Guid userId, CancellationToken ct)
    {
        if (await IsCreditedAsync(db, boulder, userId, ct))
        {
            throw new UserFacingException(SetterMessage);
        }

        var openTop = await SectionGrading.IsOpenTopAsync(db, boulder, ct);
        if (!(await LoggedLapsAsync(db, boulder, userId, openTop, ct)).Contains(lap))
        {
            throw new UserFacingException(openTop ? NeedsSendMessage : NeedsLogMessage);
        }
    }

    // Whose grade it is already. In a gym's section only of its people: a climber who adds a boulder reads its grade off the wall.
    private static async Task<bool> IsCreditedAsync(BlocwerkDbContext db, Boulder boulder, Guid userId, CancellationToken ct)
    {
        if (boulder.CreatedByUserId != userId && !await db.BoulderSetters.AnyAsync(s => s.BoulderId == boulder.Id && s.UserId == userId, ct))
        {
            return false;
        }

        var section = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Id == boulder.WallId && w.Kind == WallKind.Section).Select(w => w.GymId).FirstOrDefaultAsync(ct);
        return section is not { } gymId || await GymClimberAccess.RunsGymAsync(db, gymId, userId, ct);
    }

    // The graded laps the person has a log of, tries included: a try is enough to say what it felt like, except at an open top.
    private static async Task<HashSet<int>> LoggedLapsAsync(BlocwerkDbContext db, Boulder boulder, Guid userId, bool openTop, CancellationToken ct)
    {
        var laps = await db.Attempts
            .Where(a => a.BoulderId == boulder.Id && a.UserId == userId && (!openTop || a.Type != AttemptType.Attempt)).Select(a => a.Laps).Distinct().ToListAsync(ct);
        return laps.Select(l => LapGrades.LapFor(boulder.LapGrades, l)).ToHashSet();
    }

    private static void EnsureSeen(GradeSeen? seen, string? setGrade)
    {
        if (seen is not null && !CountedGradeVote.SameGrade(seen.SetGrade, setGrade))
        {
            throw new UserFacingException(ChangedMessage);
        }
    }

    // "V2" is both 5+ and 6A. On a 6A it is the set grade, "5+" stays 5+: what the person read decides.
    private static async Task<string> ReadGradeAsync(BlocwerkDbContext db, Boulder boulder, string grade, string? setGrade)
    {
        var label = GradeScale.Spelling(grade);
        var felt = GradeScale.FromLabel(label, setGrade) ?? throw new UserFacingException("Pick a Font or V grade.");
        if (GradeScale.IsFont(label) == false && GradeScoring.GetScore(setGrade, isFlash: false) > GradeScoring.GetScore(felt, isFlash: false))
        {
            // From above, the nearer of the two: one V step down from 6A+ is 6A, not 5+.
            felt = GradeScale.HardestFont(label!);
        }

        await BoulderService.EnsureGradeAllowedAsync(db, boulder, felt);
        return GradeScale.FromLabel(felt, near: null) ?? felt;
    }

    // The boulder with its row locked until the transaction ends, so that a vote and a decision never pass each other.
    private static async Task<Boulder> LockedAsync(BlocwerkDbContext db, Guid boulderId, int lap, CancellationToken ct)
    {
        await GradeVoteQuery.LockBoulderAsync(db, boulderId, ct);
        var boulder = await db.Boulders.FirstOrDefaultAsync(b => b.Id == boulderId, ct) ?? throw new InvalidOperationException("Boulder not found");
        return lap >= 1 && lap <= LapGrades.GradedLaps(boulder.LapGrades)
            ? boulder
            : throw new UserFacingException("This boulder has no grade for that number of laps.");
    }

    private async Task<GradeVote> SaveVoteAsync(
        Guid boulderId,
        int lap,
        GradeSeen? seen,
        Func<BlocwerkDbContext, Boulder, string?, Task<(string Grade, GymGradeLevel? Level)>> read,
        CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await OpenAsync(user, ct);
        await EnsureMemberAsync(db, boulderId, user.Id);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var boulder = await LockedAsync(db, boulderId, lap, ct);
        var setGrade = LapGrades.GradeFor(boulder.Grade, boulder.LapGrades, lap);
        await EnsureMayVoteAsync(db, boulder, lap, user.Id, ct);
        EnsureSeen(seen, setGrade);
        var (felt, level) = await read(db, boulder, setGrade);

        var vote = await db.GradeVotes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(v => v.BoulderId == boulderId && v.UserId == user.Id && v.Lap == lap, ct);
        if (vote is { Settled: false, FromProposal: false } && vote.Grade == felt && vote.LevelId == level?.Id && CountedGradeVote.SameGrade(vote.Against, setGrade))
        {
            return vote;
        }

        // A dispute that ended without anybody saying so must not hand its talk to the next one.
        await GradeDisputeThreads.LapseAsync(db, [boulderId], ct);
        if (vote is null)
        {
            vote = new GradeVote { BoulderId = boulderId, UserId = user.Id, Lap = lap, Grade = felt };
            db.GradeVotes.Add(vote);
        }

        (vote.Grade, vote.LevelId, vote.Against) = (felt, level?.Id, setGrade);
        (vote.Settled, vote.FromProposal, vote.UpdatedAt) = (false, false, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        await GradeDisputeThreads.SyncAsync(db, boulder, lap, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Grade vote on boulder {BoulderId}, lap {Lap}, by {UserId}", boulderId, lap, user.Id);
        if (push is not null && !CountedGradeVote.SameGrade(felt, setGrade))
        {
            // A gym with levels of its own has readers who see those and readers who see grades: no grade for either.
            var said = await SectionGrading.LoadForWallAsync(db, boulder.WallId, ct) is null ? felt : null;
            await push.NotifyGradeProposalAsync(boulderId, user.Id, said, lap);
        }

        return vote;
    }

    private async Task<BlocwerkDbContext> OpenAsync(User user, CancellationToken ct)
    {
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return db;
    }
}
