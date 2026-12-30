// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Gyms;

/// <summary>The grade and the level of a boulder that is added or changed.</summary>
public sealed partial class SectionBoulderService
{
    // A new boulder needs a grade, or a level in a gym with its own; only the gym's people say how hard within it.
    private static void GradeNew(Boulder boulder, IReadOnlyList<GymGradeLevel>? levels, SectionBoulderInput input, bool runs)
    {
        EnsureStillOn(levels, input);
        if (levels is not null && input.LevelId is { } level)
        {
            // "V2" is both 5+ and 6A: it reads as what the picked level counts as, where that is one of them.
            var near = levels.FirstOrDefault(l => l.Id == level)?.CountsAs;
            var own = input.Grade is null ? null : runs ? Font(input.Grade, near) : throw new UserFacingException(GradeIsTheGymsMessage);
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
        var levels = await SectionGrading.LoadAsync(db, gymId, ct);
        EnsureStillOn(levels, input);

        // "V2" is both 5+ and 6A: beside a newly picked level it reads as what that one counts as, where that is one of them.
        var near = input.LevelId != boulder.GradeLevelId ? levels?.FirstOrDefault(l => l.Id == input.LevelId)?.CountsAs : null;
        var grade = input.Grade is null ? null : Font(input.Grade, near ?? boulder.Grade);
        if (input.LevelId is { } level && levels is not null)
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

        // One from before the levels, as an older server adds it, gets its own now; that is no change of the climber's.
        if (levels is not null && boulder.GradeLevelId is null)
        {
            SectionGrading.Fit(boulder, levels);
        }

        // "At least 7B" that becomes exactly 7B is a new grade too, and ends what climbers say about it.
        var closed = !before.GradeIsExact && boulder.GradeIsExact && levels?.FirstOrDefault(l => l.Id == before.GradeLevelId) is { To: null };
        if (closed || !CountedGradeVote.SameGrade(before.Grade, boulder.Grade))
        {
            await GradeVoteQuery.SettleChangedAsync(db, boulder, closed ? null : before.Grade, boulder.LapGrades);
        }
    }

    // A new level changes what a vote in a level means, also where the grade stays; a new grade settles the votes instead.
    private static async Task RevoteAsync(
        BlocwerkDbContext db, Boulder boulder, Guid gymId, Guid? hadLevel, string? hadGrade, CancellationToken ct)
    {
        if (boulder.GradeLevelId == hadLevel || !CountedGradeVote.SameGrade(hadGrade, boulder.Grade)
            || await SectionGrading.LoadAsync(db, gymId, ct) is null)
        {
            return;
        }

        await GradeLevelMoves.ApplyAsync(db, gymId, [], [boulder], ct);
        await db.SaveChangesAsync(ct);
        await GradeDisputeThreads.SyncAsync(db, boulder, 1, ct);
        await db.SaveChangesAsync(ct);
    }

    // A level picked in a form that was open while the gym switched its own grades off: said, not dropped.
    private static void EnsureStillOn(IReadOnlyList<GymGradeLevel>? levels, SectionBoulderInput input)
    {
        if (levels is null && input.LevelId is not null)
        {
            throw new UserFacingException(GymGradeLevelService.ChangedMessage);
        }
    }

    // A label that reads as the stored grade is that grade: "V2" is both 5+ and 6A. Every section takes grades in between.
    private static string Font(string? grade, string? stored = null) =>
        GradeScale.FromLabel(grade, stored) ?? throw new UserFacingException(GradeMessage);
}
