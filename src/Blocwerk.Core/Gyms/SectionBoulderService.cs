// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc />
public sealed partial class SectionBoulderService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<SectionBoulderService> logger,
    IKioskContext? kiosk = null,
    IPushNotificationService? push = null) : ISectionBoulderService
{
    /// <inheritdoc />
    public async Task<SectionBoulderList?> ListAsync(Guid sectionId, bool archived = false, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        if (!await GymClimberAccess.OpenAsync(db, sectionId, user.Id, SectionAccess.Read, ct))
        {
            return null;
        }

        var section = await db.Walls.AsNoTracking().Where(w => w.Id == sectionId).Select(w => new { w.GymId, w.Name, w.IsActive }).SingleAsync(ct);
        var gymId = section.GymId!.Value;
        var mayAdd = section.IsActive && await GymClimberAccess.MayAddBouldersAsync(db, gymId, user.Id, ct);
        var levels = await SectionGrading.LoadAsync(db, gymId, ct);
        var boulders = await ReadAsync(db, sectionId, gymId, user.Id, archived, levels, ct);
        var runs = await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct);
        return new SectionBoulderList(
            gymId,
            sectionId,
            section.Name,
            !section.IsActive,
            mayAdd,
            runs,
            boulders,
            await MineAsync(db, sectionId, user.Id, ct),
            await Listed(db.Boulders.AsNoTracking(), runs, user.Id).AnyAsync(b => b.WallId == sectionId && b.IsArchived, ct),
            runs && section.IsActive ? await LastResetAsync(db, gymId, sectionId, ct) : null,
            SectionGrading.Offered(levels));
    }

    /// <inheritdoc />
    public async Task<SectionBoulderDetail?> GetAsync(Guid boulderId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        if (!await GymClimberAccess.OpenForBoulderAsync(db, boulderId, user.Id, SectionAccess.Read, ct))
        {
            return null;
        }

        var boulder = await db.Boulders.AsNoTracking().SingleAsync(b => b.Id == boulderId, ct);
        var section = await db.Walls.AsNoTracking().Where(w => w.Id == boulder.WallId).Select(w => new { w.GymId, w.Name, w.IsActive }).SingleAsync(ct);
        var gymId = section.GymId!.Value;
        var runs = await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct);
        var own = boulder.CreatedByUserId == user.Id;
        var by = own ? null : await GuestPeopleQueries.LoadOneAsync(db, boulder.CreatedByUserId, user.Id, ct);
        var mayAdd = await GymClimberAccess.MayAddBouldersAsync(db, gymId, user.Id, ct);
        var appAdmin = await AppAdminGuard.IsAppAdminAsync(db, user.Id, ct);
        var mayChange = (boulder.TakenDown is null || runs) && await GymClimberAccess.OpenAsync(db, boulder.WallId, user.Id, SectionAccess.TakePart, ct);
        var maySay = mayChange && await HasSaySoAsync(db, boulder, user.Id, ct);
        var levels = await SectionGrading.LoadAsync(db, gymId, ct);
        return new SectionBoulderDetail(
            await TaggedAsync(db, boulder, levels, ct),
            gymId,
            boulder.WallId,
            section.Name,
            !section.IsActive,
            by is { Showing: GuestShowing.AsThemselves } ? by.Name : null,
            own,
            mayChange && SectionBoulders.MayChange(boulder, own, runs, mayAdd),
            runs,
            mayChange && mayAdd && !boulder.IsArchived,
            mayChange && boulder.IsArchived && SectionBoulders.MayBringBack(boulder, own, runs, appAdmin),
            mayChange && runs ? await GoneBySamePersonAsync(db, boulder, gymId, ct) : 0,
            mayChange && boulder.TakenDown is null,
            runs || appAdmin,
            runs && await db.GymMembers.IgnoreQueryFilters().AnyAsync(m => m.GymId == gymId && m.UserId == user.Id && m.Role == GymRole.Admin, ct),
            await GymSharingConsent.NamingAsync(db, user.Id, ct),
            await OwnStylesAsync(db, boulderId, user.Id, ct),
            maySay,
            runs ? new SectionStyleChoice(boulder.HiddenStyles, boulder.HiddenHoldTypes) : null,
            SectionGrading.Offered(levels, boulder.GradeLevelId));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SectionBoulderView>> SimilarAsync(
        Guid sectionId, string grade, string holdColor, Guid? levelId = null, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        if (!await GymClimberAccess.OpenAsync(db, sectionId, user.Id, SectionAccess.Read, ct))
        {
            return [];
        }

        var gymId = await db.Walls.Where(w => w.Id == sectionId).Select(w => w.GymId!.Value).SingleAsync(ct);
        var levels = await SectionGrading.LoadAsync(db, gymId, ct);
        if (string.IsNullOrEmpty(grade))
        {
            grade = levels?.FirstOrDefault(l => l.Id == levelId)?.CountsAs ?? string.Empty;
        }

        var step = Span(grade).Easiest;
        if (step < 0)
        {
            return [];
        }

        // "V2" is two Font grades, and the range goes around both.
        var hardest = InBetweenGrades.Is(grade) ? Span(grade).Hardest : Step(GradeScale.HardestFont(grade));
        return (await ReadAsync(db, sectionId, gymId, user.Id, archived: false, levels, ct))
            .Where(b => b.HoldColor == holdColor
                && ((levelId is not null && b.Level?.Id == levelId)
                    || (Span(b.Grade) is { Easiest: >= 0 } other && other.Hardest >= step - 1 && other.Easiest <= hardest + 1)))
            .ToList();
    }

    // The newest set first; what has no day comes last, the newest added first.
    private static async Task<IReadOnlyList<SectionBoulderView>> ReadAsync(
        BlocwerkDbContext db, Guid sectionId, Guid gymId, Guid readerId, bool archived,
        IReadOnlyList<GymGradeLevel>? levels, CancellationToken ct)
    {
        var runs = await GymClimberAccess.RunsGymAsync(db, gymId, readerId, ct);
        var rows = await Listed(db.Boulders.AsNoTracking(), runs, readerId)
            .Where(b => b.WallId == sectionId && b.IsArchived == archived)
            .ToListAsync(ct);
        var tags = await StyleVoteQuery.TagsAsync(db, rows, ct);
        return rows.OrderByDescending(b => b.SetOn).ThenByDescending(b => b.CreatedAt).Select(b => View(b, tags[b.Id], levels)).ToList();
    }

    // The types stand in the order of the results: an attempt, a send, a flash.
    private static Task<Dictionary<Guid, AttemptType>> MineAsync(BlocwerkDbContext db, Guid sectionId, Guid readerId, CancellationToken ct) =>
        BestAsync(db.Attempts.Where(a => a.Boulder.WallId == sectionId), readerId, ct);

    private static Task<Dictionary<Guid, AttemptType>> BestAsync(IQueryable<Attempt> attempts, Guid readerId, CancellationToken ct) =>
        attempts.Where(a => a.UserId == readerId)
            .GroupBy(a => a.BoulderId)
            .Select(g => new { g.Key, Best = g.Max(a => a.Type) })
            .ToDictionaryAsync(g => g.Key, g => g.Best, ct);

    private static SectionBoulderView View(Boulder b, SectionBoulderTags tags, IReadOnlyList<GymGradeLevel>? levels) =>
        new(b.Id, b.Name, b.Grade, b.HoldColor, b.SetOn, b.CustomRule, b.IsArchived, b.TakenDown is not null, Place(b.PlanX, b.PlanY), tags,
            BoulderLevel.Of(levels, b.GradeLevelId, b.GradeIsExact));

    // The places on the Font scale a grade reaches, both ends the same for a whole one; -1 for a grade in no scale.
    private static (int Easiest, int Hardest) Span(string? grade) =>
        InBetweenGrades.Neighbours(grade) is { } between ? (Step(between.Lower), Step(between.Upper)) : (Step(grade), Step(grade));

    // The place on the Font scale, or -1 for a grade that is no whole one.
    private static int Step(string? grade) =>
        GradeScale.IsWhole(grade) ? Array.IndexOf(GradeScale.FontGrades, GradeScale.IsFont(grade) == true ? grade : GradeScale.ToFont(grade!)) : -1;

    private async Task<(BlocwerkDbContext Db, User User)> OpenAsync(CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "A gym's sections");
        var user = await currentUser.GetCurrentUserAsync();
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return (db, user);
    }
}
