// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>What hung in the gym on a day.</summary>
public sealed partial class SectionBoulderService
{
    /// <inheritdoc />
    public async Task<GymDay?> OnSessionDayAsync(Guid sessionId, CancellationToken ct = default)
    {
        if (kiosk?.IsKiosk == true || await ReaderAsync() is not { } reader)
        {
            return null;
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = reader;
        var session = await db.ClimbingSessions.AsNoTracking()
            .Where(s => s.Id == sessionId && s.UserId == reader && s.GymId != null)
            .Select(s => new { s.GymId, s.StartedAt })
            .FirstOrDefaultAsync(ct);
        if (session is null)
        {
            return null;
        }

        // The day the server checks a tick against: the session's start on the reader's calendar.
        var day = PersonDay.Of(session.StartedAt, await PersonDay.ZoneOfAsync(db, reader));
        return await OnDayAsync(session.GymId!.Value, day, ct);
    }

    /// <inheritdoc />
    public async Task<GymDay> OnDayAsync(Guid gymId, DateOnly day, CancellationToken ct = default)
    {
        var none = new GymDay(day, []);

        // The years first: at either end of the calendar a day has no start or end.
        if (day.Year is < 2000 or > 9000 || kiosk?.IsKiosk == true || await ReaderAsync() is not { } reader)
        {
            return none;
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = reader;
        if (!await GymClimberAccess.MayReadAsync(db, gymId, reader, ct))
        {
            return none;
        }

        var sections = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.GymId == gymId && w.Kind == WallKind.Section && w.IsActive)
            .OrderBy(w => w.Name).ThenBy(w => w.Id)
            .Select(w => new { w.Id, w.Name })
            .ToListAsync(ct);
        var ids = sections.Select(s => s.Id).ToArray();
        var zone = await PersonDay.ZoneOfAsync(db, reader);
        var rows = await GymDayRules.Hung(db.Boulders.IgnoreQueryFilters().AsNoTracking().Where(b => ids.Contains(b.WallId)), day, zone)
            .OrderBy(b => b.SetOn == null).ThenByDescending(b => b.SetOn).ThenByDescending(b => b.CreatedAt)
            .Select(b => new { b.Id, b.WallId, b.Name, b.Grade, b.HoldColor, b.SetOn, b.PlanX, b.PlanY, b.IsArchived, b.GradeLevelId, b.GradeIsExact })
            .ToListAsync(ct);
        var own = await GymDayRules.OwnBestAsync(db, reader, rows.ConvertAll(b => b.Id), day, zone, ct);
        var levels = await SectionGrading.LoadAsync(db, gymId, ct);
        var boulders = rows.ToLookup(b => b.WallId, b => new GymDayBoulder(
            b.Id, b.Name, b.Grade, b.HoldColor, b.SetOn, Place(b.PlanX, b.PlanY), b.IsArchived, own.TryGetValue(b.Id, out var best) ? best : null,
            BoulderLevel.Of(levels, b.GradeLevelId, b.GradeIsExact)));
        return new GymDay(day, sections.Where(s => boulders[s.Id].Any())
            .Select(s => new GymDaySection(s.Id, s.Name, boulders[s.Id].ToList()))
            .ToList());
    }
}
