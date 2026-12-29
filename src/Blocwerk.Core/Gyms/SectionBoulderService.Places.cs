// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>Where boulders stand on the gym's map.</summary>
public sealed partial class SectionBoulderService
{
    /// <summary>The refusal of a place outside the section, or in one that is not drawn.</summary>
    public const string PlaceMessage = "Please tap inside the section.";

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymMapBoulder>> OnMapAsync(Guid gymId, CancellationToken ct = default)
    {
        if (kiosk?.IsKiosk == true || await ReaderAsync() is not { } reader)
        {
            return [];
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = reader;
        if (!await GymClimberAccess.MayReadAsync(db, gymId, reader, ct))
        {
            return [];
        }

        var runs = await GymClimberAccess.RunsGymAsync(db, gymId, reader, ct);
        var open = db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId && w.Kind == WallKind.Section && w.IsActive).Select(w => w.Id);
        var rows = await Listed(db.Boulders.IgnoreQueryFilters().AsNoTracking(), runs, reader)
            .Where(b => open.Contains(b.WallId) && !b.IsArchived)
            .OrderBy(b => b.SetOn == null).ThenByDescending(b => b.SetOn).ThenByDescending(b => b.CreatedAt)
            .ToListAsync(ct);
        var tags = await StyleVoteQuery.TagsAsync(db, rows, ct);
        var levels = await SectionGrading.LoadAsync(db, gymId, ct);
        var mine = await BestAsync(db.Attempts.IgnoreQueryFilters().Where(a => open.Contains(a.Boulder.WallId)), reader, ct);
        return rows.ConvertAll(b => new GymMapBoulder(
            b.Id, b.WallId, b.Name, b.Grade, b.HoldColor, b.SetOn, Place(b.PlanX, b.PlanY), mine.TryGetValue(b.Id, out var best) ? best : null, tags[b.Id],
            BoulderLevel.Of(levels, b.GradeLevelId, b.GradeIsExact)));
    }

    private static SectionBoulderPlace? Place(double? x, double? y) => x is { } left && y is { } top ? new SectionBoulderPlace(left, top) : null;

    // Only a place inside the section as climbers see it now; without one in the input the boulder keeps its own.
    private static async Task PutAsync(BlocwerkDbContext db, Boulder boulder, Guid gymId, SectionBoulderPlaceChange? change, CancellationToken ct)
    {
        if (change is null)
        {
            return;
        }

        if (change.To is not { } to)
        {
            (boulder.PlanX, boulder.PlanY) = (null, null);
            return;
        }

        var map = await GymMapReads.VersionAsync(db, gymId, (await GymMapReads.PlanAsync(db, gymId, ct))?.PublishedNumber, ct);
        var section = map?.Floors.SelectMany(f => f.Sections).FirstOrDefault(s => s.Id == boulder.WallId);
        var (x, y) = (Math.Round(to.X, 3), Math.Round(to.Y, 3));
        if (!GymMapShape.Contains(section?.Points, x, y))
        {
            throw new UserFacingException(PlaceMessage);
        }

        (boulder.PlanX, boulder.PlanY) = (x, y);
    }
}
