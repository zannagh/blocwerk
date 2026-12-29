// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>Adding, changing and archiving.</summary>
public sealed partial class SectionBoulderService
{
    /// <summary>The longest name.</summary>
    public const int NameMaxLength = 64;

    /// <summary>The most boulders that stand in one section at a time.</summary>
    public const int MaxStanding = 300;

    /// <summary>The refusal for anybody who may not, and for a section or boulder that is not there or closed.</summary>
    public const string NotAllowed = "You can't change the boulders of this section.";

    /// <summary>The refusal of a grade that is in no scale.</summary>
    public const string GradeMessage = "Please pick a grade.";

    /// <summary>The refusal of a colour that is not offered.</summary>
    public const string ColorMessage = "Please pick the colour of the holds.";

    /// <summary>The refusal of a name over <see cref="NameMaxLength"/>.</summary>
    public const string NameMessage = "A name can have at most 64 characters.";

    /// <summary>The refusal of a rule over <see cref="Boulder.CustomRuleMaxLength"/>.</summary>
    public const string RuleMessage = "A rule can have at most 200 characters.";

    /// <summary>The refusal of a day that has not come yet.</summary>
    public const string SetOnMessage = "The day it was set can't be in the future.";

    /// <summary>The refusal over <see cref="MaxStanding"/>.</summary>
    public const string FullMessage = "This section has as many boulders as it can have. Archive the ones that are gone first.";

    /// <summary>The refusal of another grade by somebody who does not run the gym.</summary>
    public const string GradeIsTheGymsMessage = "The gym's people decide the grade. You can say what it felt like once you logged it.";

    /// <inheritdoc />
    public async Task<SectionBoulderView> AddAsync(Guid sectionId, SectionBoulderInput input, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        TermsGuard.EnsureAccepted(user, kiosk);
        var gymId = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == sectionId && w.Kind == WallKind.Section).Select(w => w.GymId).FirstOrDefaultAsync(ct);
        if (gymId is not { } gym
            || !await GymClimberAccess.MayAddBouldersAsync(db, gym, user.Id, ct)
            || !await GymClimberAccess.OpenAsync(db, sectionId, user.Id, SectionAccess.TakePart, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        // The climber's own row is held first: the daily limit holds for several boulders at once too.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var runs = await GymClimberAccess.RunsGymAsync(db, gym, user.Id, ct);
        var levels = await SectionGrading.LoadForNewAsync(db, gym, ct);
        if (!runs)
        {
            await LimitLock.LockPersonAsync(db, user.Id, ct);
        }

        await SectionLimits.EnsureRoomAsync(db, user.Id, ActivityType.BoulderCreated, ct);
        await EnsureNotFullAsync(db, sectionId, ct);
        var boulder = new Boulder { WallId = sectionId, Name = string.Empty, CreatedByUserId = user.Id, PublishedAt = DateTimeOffset.UtcNow };
        Fill(boulder, input);
        Name(boulder, input, runs);
        await PutAsync(db, boulder, gym, input.Place, ct);
        GradeNew(boulder, levels, input, runs);
        db.Boulders.Add(boulder);

        // The entry the daily limit counts, in the same save.
        db.ActivityLog.Add(new ActivityLogEntry
        {
            WallId = sectionId, BoulderId = boulder.Id, UserId = user.Id, Type = ActivityType.BoulderCreated, Details = boulder.Name,
        });
        await db.SaveChangesAsync(ct);

        // The save waited for a map that was being published: it may have closed the section or filled it.
        await EnsureStillTakesAsync(db, sectionId, ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Boulder {BoulderId} added to section {SectionId} by {UserId}", boulder.Id, sectionId, user.Id);
        return await TaggedAsync(db, boulder, ct);
    }

    /// <inheritdoc />
    public async Task<SectionBoulderView> EditAsync(Guid boulderId, SectionBoulderInput input, CancellationToken ct = default)
    {
        var (db, boulder, gymId, runs) = await ChangeAsync(boulderId, SectionBoulders.MayChange, ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Its grade as it is now: a change of the gym's levels, or a decision, comes first or waits.
        await GradeVoteQuery.LockBoulderAsync(db, boulderId, ct);
        await db.Entry(boulder).ReloadAsync(ct);
        Fill(boulder, input);
        Name(boulder, input, runs);
        await PutAsync(db, boulder, gymId, input.Place, ct);
        await RegradeAsync(db, boulder, gymId, input, runs, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await TaggedAsync(db, boulder, ct);
    }

    /// <inheritdoc />
    public async Task ArchiveAsync(Guid boulderId, CancellationToken ct = default)
    {
        // Who may add there may say that any boulder is gone.
        var (db, boulder, gymId, runs) = await ChangeAsync(boulderId, (_, _, _, mayAdd) => mayAdd, ct);
        await using var held = db;

        // Locked: of two people who say so at once, one is recorded, and a take-down is never recorded as this.
        // The climber's own row comes first: the daily limit holds for several boulders at once too.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!runs)
        {
            await LimitLock.LockPersonAsync(db, db.CurrentUserId, ct);
        }

        await GradeVoteQuery.LockBoulderAsync(db, boulderId, ct);
        await db.Entry(boulder).ReloadAsync(ct);
        if (boulder.IsArchived)
        {
            return;
        }

        if (!runs)
        {
            await SectionLimits.EnsureRoomToArchiveAsync(db, db.CurrentUserId, ct);
        }

        SectionArchiveLog.Archive(db, boulder, gymId, db.CurrentUserId);
        await db.SaveChangesAsync(ct);

        // Counted while the climber's row is held: of several at once exactly one reaches the number and tells the team.
        var many = !runs && await SectionArchiveLog.CountTodayAsync(db, gymId, db.CurrentUserId, ct) == SectionLimits.ArchivedNotice;
        await transaction.CommitAsync(ct);
        if (many && push is not null)
        {
            // Takes no cancellation: the boulder is archived, and the next one tells nobody.
            await push.NotifyManyArchivedAsync(gymId, boulderId, SectionLimits.ArchivedNotice, await TeamAsync(db, gymId));
        }
    }

    /// <inheritdoc />
    public async Task<int> ResetAsync(Guid sectionId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        TermsGuard.EnsureAccepted(user, kiosk);
        if (!await GymClimberAccess.OpenAsync(db, sectionId, user.Id, SectionAccess.Manage, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        var section = await db.Walls.AsNoTracking().Where(w => w.Id == sectionId).Select(w => new { w.GymId, w.Name }).SingleAsync(ct);

        // After the gym's lock: a map being published may move these boulders away first.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [section.GymId!.Value], ct);
        var standing = await db.Boulders.Where(b => b.WallId == sectionId && !b.IsArchived).ToListAsync(ct);
        if (standing.Count == 0)
        {
            return 0;
        }

        // One time for all and for the entry: by it they are found again when the reset is undone.
        var now = DateTimeOffset.UtcNow;
        foreach (var boulder in standing)
        {
            boulder.IsArchived = true;
            boulder.ArchivedAt = now;
        }

        var details = $"{standing.Count} boulders in {section.Name}";
        db.GymLog.Add(new GymLogEntry { GymId = section.GymId!.Value, ActorId = user.Id, Type = GymLogType.SectionReset, Details = details, Timestamp = now });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Section {SectionId} reset by {UserId}: {Count} boulders archived", sectionId, user.Id, standing.Count);
        return standing.Count;
    }

    // Everything but the grade. A boulder without a name is called by its colour, also when that changes; its grade stands
    // beside the name wherever it is shown.
    private static void Fill(Boulder boulder, SectionBoulderInput input)
    {
        if (!SectionColors.Keys.Contains(input.HoldColor))
        {
            throw new UserFacingException(ColorMessage);
        }

        // One day ahead is today further east.
        if (input.SetOn > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1))
        {
            throw new UserFacingException(SetOnMessage);
        }

        var name = input.Name?.Trim() ?? string.Empty;
        if (name.Length > NameMaxLength)
        {
            throw new UserFacingException(NameMessage);
        }

        if (input.Rule?.Trim().Length > Boulder.CustomRuleMaxLength)
        {
            throw new UserFacingException(RuleMessage);
        }

        ProhibitedWordList.EnsureAllowedChange(name, boulder.Name);
        var unnamed = name.Length == 0 || (boulder.HoldColor is { } old && name == SectionColors.Name(old));
        boulder.CustomRule = BoulderCustomRule.Normalize(input.Rule, boulder.CustomRule);
        boulder.Name = unnamed ? SectionColors.Name(input.HoldColor) : name;
        boulder.HoldColor = input.HoldColor;
        boulder.SetOn = input.SetOn;
    }

    // A new boulder needs a grade, or a level in a gym with its own; only the gym's people say how hard within it.
    private static void GradeNew(Boulder boulder, IReadOnlyList<GymGradeLevel>? levels, SectionBoulderInput input, bool runs)
    {
        if (levels is not null && input.LevelId is { } level)
        {
            var own = input.Grade is null ? null : runs ? Font(input.Grade) : throw new UserFacingException(GradeIsTheGymsMessage);
            SectionGrading.Pick(boulder, levels, level, own);
            return;
        }

        boulder.Grade = Font(input.Grade);
        if (levels is not null)
        {
            SectionGrading.Fit(boulder, levels);
        }
    }

    // The grade and the level of a changed boulder, which are the gym's to change. Its row is held.
    private static async Task RegradeAsync(
        BlocwerkDbContext db, Boulder boulder, Guid gymId, SectionBoulderInput input, bool runs, CancellationToken ct)
    {
        var before = (boulder.Grade, boulder.GradeLevelId, boulder.GradeIsExact);
        var grade = input.Grade is null ? null : Font(input.Grade, boulder.Grade);
        if (input.LevelId is { } level && await SectionGrading.LoadAsync(db, gymId, ct) is { } levels)
        {
            SectionGrading.Pick(boulder, levels, level, grade);
        }
        else if (grade is not null && !CountedGradeVote.SameGrade(boulder.Grade, grade))
        {
            boulder.Grade = grade;
            await SectionGrading.RegradeAsync(db, boulder, ct);
        }

        if (!runs && before != (boulder.Grade, boulder.GradeLevelId, boulder.GradeIsExact))
        {
            throw new UserFacingException(GradeIsTheGymsMessage);
        }

        if (!CountedGradeVote.SameGrade(before.Grade, boulder.Grade))
        {
            await GradeVoteQuery.SettleChangedAsync(db, boulder, before.Grade, boulder.LapGrades);
        }
    }

    // A label that reads as the stored grade is that grade: "V2" is both 5+ and 6A. Every section takes grades in between.
    private static string Font(string? grade, string? stored = null) =>
        GradeScale.FromLabel(grade, stored) ?? throw new UserFacingException(GradeMessage);

    private static Task<List<Guid>> TeamAsync(BlocwerkDbContext db, Guid gymId) =>
        db.GymMembers.IgnoreQueryFilters()
            .Where(m => m.GymId == gymId && m.User.DeletedAt == null && m.User.SuspendedAt == null)
            .Select(m => m.UserId).ToListAsync();

    private static async Task EnsureNotFullAsync(BlocwerkDbContext db, Guid sectionId, CancellationToken ct)
    {
        if (await db.Boulders.CountAsync(b => b.WallId == sectionId && !b.IsArchived, ct) >= MaxStanding)
        {
            throw new UserFacingException(FullMessage);
        }
    }

    private static async Task EnsureStillTakesAsync(BlocwerkDbContext db, Guid sectionId, CancellationToken ct)
    {
        if (!await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == sectionId && w.IsActive, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        if (await db.Boulders.CountAsync(b => b.WallId == sectionId && !b.IsArchived, ct) > MaxStanding)
        {
            throw new UserFacingException(FullMessage);
        }
    }

    // The boulder, tracked, on a context opened for it, for whom the rule lets: it is asked with the boulder, whether it is their
    // own, whether they run the gym and whether they may add there.
    private async Task<(BlocwerkDbContext Db, Boulder Boulder, Guid GymId, bool RunsGym)> ChangeAsync(
        Guid boulderId, Func<Boulder, bool, bool, bool, bool> may, CancellationToken ct)
    {
        var (db, user) = await OpenAsync(ct);
        try
        {
            if (await GymClimberAccess.OpenToChangeAsync(db, boulderId, user.Id, ct))
            {
                var boulder = await db.Boulders.SingleAsync(b => b.Id == boulderId, ct);
                var gymId = await db.Walls.Where(w => w.Id == boulder.WallId).Select(w => w.GymId!.Value).SingleAsync(ct);
                var runs = await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct);
                var mayAdd = await GymClimberAccess.MayAddBouldersAsync(db, gymId, user.Id, ct);
                if (may(boulder, boulder.CreatedByUserId == user.Id, runs, mayAdd))
                {
                    TermsGuard.EnsureAccepted(user, kiosk);
                    return (db, boulder, gymId, runs);
                }
            }

            throw new UnauthorizedAccessException(NotAllowed);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
