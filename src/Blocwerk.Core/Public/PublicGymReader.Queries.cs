// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>The queries that lift the query filters, each with all of its conditions.</summary>
public sealed partial class PublicGymReader
{
    private static IQueryable<Wall> OpenSections(BlocwerkDbContext db, Guid gymId) =>
        db.Walls.IgnoreQueryFilters()
            .Where(w => w.GymId == gymId && !w.Gym!.IsHidden && w.Kind == WallKind.Section && w.IsActive);

    // As on public walls, a reported boulder waits for the decision. The lifted filters open the reports to this query too.
    private static IQueryable<Boulder> Standing(BlocwerkDbContext db, Guid gymId)
    {
        var reported = GuestReports.Open(db, ReportTargetKind.Boulder);
        return db.Boulders.IgnoreQueryFilters()
            .Where(b => b.Wall.GymId == gymId && !b.Wall.Gym!.IsHidden && b.Wall.Kind == WallKind.Section && b.Wall.IsActive
                && !b.IsDraft && !b.IsArchived && b.TakenDown == null && !reported.Contains(b.Id));
    }

    // The latest set first; what has no day comes last, the newest added first.
    private static async Task<List<(Guid SectionId, string SectionName, PublicSectionBoulder Boulder)>> ReadAsync(
        BlocwerkDbContext db, Guid gymId, IQueryable<Boulder> standing, CancellationToken ct, int limit = SectionBoulderService.MaxStanding)
    {
        var rows = await standing
            .OrderBy(b => b.SetOn == null).ThenByDescending(b => b.SetOn).ThenByDescending(b => b.CreatedAt)
            .Take(limit)
            .Select(b => new
            {
                b.Id, b.WallId, Section = b.Wall.Name, b.Name, b.Grade, b.HoldColor, b.SetOn, b.CustomRule, b.PlanX, b.PlanY, b.Styles, b.HoldTypes,
                b.GradeLevelId, b.GradeIsExact,
            })
            .ToListAsync(ct);
        var levels = await LevelsAsync(db, gymId, ct);
        return rows.ConvertAll(b => (b.WallId, b.Section, new PublicSectionBoulder(
            b.Id,
            b.Name,
            b.Grade,
            b.HoldColor,
            b.SetOn,
            b.CustomRule,
            b.PlanX is { } x && b.PlanY is { } y ? new SectionBoulderPlace(x, y) : null,
            [.. BoulderStyles.Split(b.Styles).Select(BoulderStyles.Label)],
            [.. BoulderHoldTypes.Split(b.HoldTypes).Select(BoulderHoldTypes.Label)],
            BoulderLevel.Of(levels, b.GradeLevelId, b.GradeIsExact))));
    }

    // The gym's own grades, while they are on. Read whole: a level holds nothing of anybody.
    private static Task<List<GymGradeLevel>> LevelsAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        db.GymGradeLevels.IgnoreQueryFilters().AsNoTracking()
            .Where(l => l.GymId == gymId && !l.Gym!.IsHidden && l.Gym.UsesGradeLevels)
            .ToListAsync(ct);

    // The published map as GymMapGymSections.AsRead has it, from the open sections alone: no closed section's name is even read.
    private static async Task<GymMapDocument?> MapAsync(BlocwerkDbContext db, Guid gymId, Dictionary<Guid, string> open, CancellationToken ct)
    {
        var number = await db.GymPlans.IgnoreQueryFilters()
            .Where(p => p.GymId == gymId && !p.Gym.IsHidden)
            .Select(p => p.PublishedNumber)
            .FirstOrDefaultAsync(ct);
        if (number is null)
        {
            return null;
        }

        var content = await db.GymPlanVersions.IgnoreQueryFilters()
            .Where(v => v.GymId == gymId && !v.Gym.IsHidden && v.Number == number)
            .Select(v => v.Content)
            .FirstOrDefaultAsync(ct);
        return content is null
            ? null
            : GymMapGymSections.Map(GymMapJson.Read(content), s => open.ContainsKey(s.Id), s => s with { Name = open[s.Id] }) with { Removed = null };
    }
}
