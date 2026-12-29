// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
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
        return (await PlanAsync(db, gymId, gradesAreExact, corrections: null, ct))
            .Where(p => !p.Boulder.IsArchived)
            .Select(p => new SwitchOnBoulder(p.Boulder.Id, p.Boulder.Name, p.Boulder.Grade, p.Level, p.Grade))
            .ToList();
    }

    /// <inheritdoc />
    public async Task SwitchOnAsync(
        Guid gymId, bool gradesAreExact, IReadOnlyDictionary<Guid, Guid>? corrections = null, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(gymId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        var gym = await db.Gyms.SingleAsync(g => g.Id == gymId, ct);
        if (gym.UsesGradeLevels)
        {
            return;
        }

        var plan = await PlanAsync(db, gymId, gradesAreExact, corrections, ct);
        foreach (var p in plan)
        {
            (p.Boulder.GradeLevelId, p.Boulder.GradeIsExact) = (p.Level, p.IsExact);
        }

        var moves = plan.Where(p => p.Grade is not null).Select(p => (p.Boulder, p.Grade!)).ToList();
        await GradeLevelMoves.ApplyAsync(db, moves, ct);
        gym.UsesGradeLevels = true;
        await GymMapBoulderWrites.SaveAcrossSectionsAsync(db, ct);
        await transaction.CommitAsync(ct);
        await GradeDisputeThreads.LapseAsync(contexts, moves.Select(m => m.Boulder.Id).ToList(), ct);
        logger.LogInformation("Gym {GymId} switched its own grades on for {Count} boulders", gymId, plan.Count);
    }

    /// <inheritdoc />
    public async Task SwitchOffAsync(Guid gymId, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(gymId, ct);
        var gym = await db.Gyms.SingleAsync(g => g.Id == gymId, ct);
        gym.UsesGradeLevels = false;
        await db.SaveChangesAsync(ct);
    }

    // What each boulder of the gym gets. An archived one keeps its grade, without a level from before as its own. One that has
    // a level keeps it: a rough one that stands follows what the level counts as now.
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
            var isExact = boulder.GradeLevelId is null ? boulder.IsArchived || exact : boulder.GradeIsExact;
            var level = corrections?.TryGetValue(boulder.Id, out var chosen) == true && !boulder.IsArchived
                ? levels.FirstOrDefault(l => l.Id == chosen && !l.IsRetired) ?? throw new UserFacingException(ChangedMessage)
                : !isExact && boulder.GradeLevelId is { } had
                    ? levels.First(l => l.Id == had)
                    : GradeLevelRules.Fit(levels, boulder.Grade, boulder.GradeLevelId);

            // A boulder whose grade is in no scale stays without a level.
            if (level is not null)
            {
                plan.Add((boulder, level.Id, isExact, isExact || boulder.IsArchived ? boulder.Grade : level.CountsAs));
            }
        }

        return plan;
    }
}
