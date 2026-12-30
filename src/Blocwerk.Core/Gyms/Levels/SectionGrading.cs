// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>How a section boulder's level and grade stay together.</summary>
internal static class SectionGrading
{
    /// <summary>The gym's levels while its own grades are on, else null. For a boulder whose row the caller holds.</summary>
    public static async Task<IReadOnlyList<GymGradeLevel>?> LoadAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        await IsOnAsync(db, gymId, ct)
            ? await db.GymGradeLevels.AsNoTracking().Where(l => l.GymId == gymId).ToListAsync(ct)
            : null;

    /// <summary>As <see cref="LoadAsync"/> for the gym of a section; null for a wall.</summary>
    public static async Task<IReadOnlyList<GymGradeLevel>?> LoadForWallAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId && w.Kind == WallKind.Section)
            .Select(w => w.GymId).FirstOrDefaultAsync(ct) is { } gymId
            ? await LoadAsync(db, gymId, ct)
            : null;

    /// <summary>
    /// Whether the gym says only "at least" the boulder's grade: its level is open to the top and nobody said how hard it is. Also
    /// while the gym's grades are off, so that switching them off changes no points.
    /// </summary>
    public static async Task<bool> IsOpenTopAsync(BlocwerkDbContext db, Boulder boulder, CancellationToken ct) =>
        boulder is { GradeIsExact: false, GradeLevelId: { } level }
        && await db.GymGradeLevels.IgnoreQueryFilters().AnyAsync(l => l.Id == level && l.To == null, ct);

    /// <summary>The levels a form offers, the easiest first: not the retired ones, but the one the boulder has.</summary>
    public static IReadOnlyList<GymGradeLevel>? Offered(IReadOnlyList<GymGradeLevel>? levels, Guid? had = null) =>
        levels?.Where(l => !l.IsRetired || l.Id == had).OrderBy(l => l.Position).ToList();

    /// <summary>
    /// <see cref="LoadAsync"/> for a boulder that is being added, which has no row yet: the gym's row is held instead until the
    /// caller's transaction ends, so it is never graded by a table that is just being changed.
    /// </summary>
    public static async Task<IReadOnlyList<GymGradeLevel>?> LoadForNewAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        // Held first: asked before, a switch-on at the same moment would be missed.
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        return await LoadAsync(db, gymId, ct);
    }

    /// <summary>
    /// A picked level: without a grade the boulder's is the level's rough one, with a grade that is its own. A retired level
    /// is only for the boulder that has it.
    /// </summary>
    public static void Pick(Boulder boulder, IReadOnlyList<GymGradeLevel> levels, Guid levelId, string? grade)
    {
        var level = levels.FirstOrDefault(l => l.Id == levelId && (!l.IsRetired || l.Id == boulder.GradeLevelId))
            ?? throw new UserFacingException(GymGradeLevelService.ChangedMessage);
        (boulder.GradeLevelId, boulder.GradeIsExact, boulder.Grade) = (level.Id, grade is not null, grade ?? level.CountsAs);
    }

    /// <summary>A new boulder with a grade and no level, as an older app sends it: the grade is its own and finds its level.</summary>
    public static void Fit(Boulder boulder, IReadOnlyList<GymGradeLevel> levels)
    {
        boulder.GradeLevelId = GradeLevelRules.Fit(levels, boulder.Grade)?.Id;
        boulder.GradeIsExact = boulder.GradeLevelId is not null;
    }

    /// <summary>
    /// Boulders that stand again are graded as those that stood all along: a rough one follows what its level counts as now,
    /// and one without a level gets the one that fits its grade. The caller holds their rows.
    /// </summary>
    /// <returns>The boulders whose grade or votes may have moved and their disputes with them.</returns>
    public static async Task<IReadOnlyList<Guid>> FollowAsync(
        BlocwerkDbContext db, Guid gymId, IReadOnlyList<Boulder> boulders, CancellationToken ct)
    {
        if (await LoadAsync(db, gymId, ct) is not { } levels)
        {
            return [];
        }

        foreach (var boulder in boulders.Where(b => b.GradeLevelId is null))
        {
            Fit(boulder, levels);
        }

        var moves = boulders.Where(b => !b.GradeIsExact && b.GradeLevelId is not null)
            .Select(b => (b, levels.First(l => l.Id == b.GradeLevelId).CountsAs))
            .ToList();
        return await GradeLevelMoves.ApplyAsync(db, gymId, moves, boulders, ct);
    }

    /// <summary>
    /// The gym's decision on a disputed grade is the boulder's own and says how hard it is: it never moves the level, also
    /// outside its range. One without a level gets one as for any grade. The caller holds the boulder's row.
    /// </summary>
    public static async Task DecidedAsync(BlocwerkDbContext db, Boulder boulder, CancellationToken ct)
    {
        if (boulder.GradeLevelId is null)
        {
            await RegradeAsync(db, boulder, ct);
            return;
        }

        boulder.GradeIsExact = true;
    }

    /// <summary>
    /// A grade somebody gave a boulder is its own. It keeps its level while that level's range holds it, also while the gym's
    /// grades are off. A wall's boulder, and one without a level while they are off, is left as it is. The caller holds the
    /// boulder's row, which a change of the table takes too.
    /// </summary>
    public static async Task RegradeAsync(BlocwerkDbContext db, Boulder boulder, CancellationToken ct)
    {
        var gym = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Id == boulder.WallId && w.Kind == WallKind.Section)
            .Join(db.Gyms.IgnoreQueryFilters(), w => w.GymId, g => g.Id, (_, g) => new { g.Id, g.UsesGradeLevels })
            .FirstOrDefaultAsync(ct);
        if (gym is null || (!gym.UsesGradeLevels && boulder.GradeLevelId is null))
        {
            return;
        }

        var levels = await db.GymGradeLevels.AsNoTracking().Where(l => l.GymId == gym.Id).ToListAsync(ct);
        boulder.GradeLevelId = GradeLevelRules.Fit(levels, boulder.Grade, boulder.GradeLevelId)?.Id ?? boulder.GradeLevelId;
        boulder.GradeIsExact = boulder.GradeLevelId is not null;
    }

    private static Task<bool> IsOnAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        db.Gyms.IgnoreQueryFilters().AnyAsync(g => g.Id == gymId && g.UsesGradeLevels, ct);
}
