// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>Switching a gym's grades on and off.</summary>
public sealed partial class GymGradeLevelService
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<SwitchOnBoulder>> PreviewSwitchOnAsync(
        Guid gymId, bool gradesAreExact, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(gymId, ct);
        var plan = await PlanAsync(db, gymId, gradesAreExact, corrections: null, ct);
        var sections = await db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId && w.Kind == WallKind.Section)
            .ToDictionaryAsync(w => w.Id, w => w.Name, ct);
        return plan
            .Where(p => !p.Boulder.IsArchived)
            .Select(p => new SwitchOnBoulder(
                p.Boulder.Id, p.Boulder.Name, p.Boulder.Grade, p.Level, p.Grade, sections[p.Boulder.WallId], p.Boulder.HoldColor,
                gradesAreExact || (p.Boulder.GradeLevelId is not null && p.Boulder.GradeIsExact)))
            .ToList();
    }

    /// <inheritdoc />
    public async Task SwitchOnAsync(
        Guid gymId, bool gradesAreExact, string seen, IReadOnlyDictionary<Guid, Guid>? corrections = null, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(gymId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var gym = await LockAsync(db, gymId, ct);
        await EnsureSeenAsync(db, gym, seen, ct);
        if (gym.UsesGradeLevels)
        {
            throw new UserFacingException(ChangedMessage);
        }

        var plan = await PlanAsync(db, gymId, gradesAreExact, corrections, ct);
        foreach (var p in plan)
        {
            (p.Boulder.GradeLevelId, p.Boulder.GradeIsExact) = (p.Level, p.IsExact);
        }

        var moves = plan.Where(p => p.Grade is not null).Select(p => (p.Boulder, p.Grade!)).ToList();
        var touched = await GradeLevelMoves.ApplyAsync(db, gymId, moves, await GradeLevelMoves.VotedInLevelsAsync(db, gymId, ct), ct);
        gym.UsesGradeLevels = true;
        Log(db, gym, GymLogType.GradeLevelsOn);
        await GymMapBoulderWrites.SaveAcrossSectionsAsync(db, ct);
        await transaction.CommitAsync(ct);
        await GradeDisputeThreads.LapseAsync(contexts, touched, CancellationToken.None);
        logger.LogInformation("Gym {GymId} switched its own grades on for {Count} boulders", gymId, plan.Count);
    }

    /// <inheritdoc />
    public async Task SwitchOffAsync(Guid gymId, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(gymId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var gym = await LockAsync(db, gymId, ct);
        if (!gym.UsesGradeLevels)
        {
            return;
        }

        gym.UsesGradeLevels = false;
        Log(db, gym, GymLogType.GradeLevelsOff);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // What each boulder of the gym gets. One that has a level from before keeps it, with its own grade: a rough one follows
    // what the level counts as now, unless the grades are said to be exact, which never changes a grade. A boulder without a
    // level gets the fitting one; an archived one keeps its grade as its own.
    private static async Task<List<(Boulder Boulder, Guid Level, bool IsExact, string? Grade)>> PlanAsync(
        BlocwerkDbContext db, Guid gymId, bool exact, IReadOnlyDictionary<Guid, Guid>? corrections, CancellationToken ct)
    {
        var levels = await Levels(db, gymId).AsNoTracking().ToListAsync(ct);
        if (levels.All(l => l.IsRetired))
        {
            throw new UserFacingException(GradeLevelRules.CountMessage);
        }

        var plan = new List<(Boulder, Guid, bool, string?)>();
        foreach (var boulder in await GradeLevelMoves.SectionBoulders(db, gymId).ToListAsync(ct))
        {
            var had = levels.FirstOrDefault(l => l.Id == boulder.GradeLevelId);
            var level = corrections?.TryGetValue(boulder.Id, out var chosen) == true && !boulder.IsArchived
                ? levels.FirstOrDefault(l => l.Id == chosen && !l.IsRetired) ?? throw new UserFacingException(ChangedMessage)
                : had ?? GradeLevelRules.Fit(levels, boulder.Grade);

            // A boulder whose grade is in no scale stays without a level.
            if (level is null)
            {
                continue;
            }

            var isExact = had is null
                ? boulder.IsArchived || exact
                : boulder.GradeIsExact || (exact && !boulder.IsArchived && !CountedGradeVote.SameGrade(boulder.Grade, level.CountsAs));
            plan.Add((boulder, level.Id, isExact, isExact || boulder.IsArchived ? boulder.Grade : level.CountsAs));
        }

        return plan;
    }
}
