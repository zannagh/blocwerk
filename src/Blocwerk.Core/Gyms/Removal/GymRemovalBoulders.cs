// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms.Removal;

/// <summary>
/// The boulders of a gym that is deleted. Everything people added to them goes. A boulder nobody logged goes too; one
/// somebody logged stays as name, grade and circuit grades, which the climbers' logs, statistics and rating read.
/// Set-based, so a large gym takes a few statements, and no attempt is touched.
/// </summary>
internal static class GymRemovalBoulders
{
    public static async Task<IReadOnlyList<BetaVideoFiles>> StripAsync(
        BlocwerkDbContext db, IReadOnlyList<Guid> sectionIds, bool removeNames, ILogger logger, CancellationToken ct)
    {
        var boulders = db.Boulders.IgnoreQueryFilters().Where(b => sectionIds.Contains(b.WallId));
        var ids = boulders.Select(b => b.Id);
        // Held first, so that a change of a boulder or a tick under way finishes before anything is read.
        await HoldAsync(db, sectionIds, ct);
        await GymRemovalClimbers.TellAsync(db, sectionIds, ct);

        // Before the votes, setters and roles go, which decide whose vote counts.
        foreach (var (boulderId, points) in await GradeDisputes.ToKeepAsync(db, await ids.ToListAsync(ct), ct))
        {
            await boulders.Where(b => b.Id == boulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.KeptPoints, points), ct);
        }

        var clips = await ClipsOfDeletedBoulders.DeleteRowsAsync(db, boulders, logger, ct);

        await db.GradeDiscussionMessages.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.GradeDiscussions.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.BoulderComments.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.BoulderRatings.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.BoulderFavorites.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.BoulderProjects.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.GradeProposals.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.GradeVotes.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.BoulderStyleVotes.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.BoulderSetters.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.BoulderHoldMoves.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);
        await db.BoulderHolds.IgnoreQueryFilters().Where(x => ids.Contains(x.BoulderId)).ExecuteDeleteAsync(ct);

        await DeleteUnloggedAsync(db, sectionIds, ct);
        await boulders.ExecuteUpdateAsync(
            s => s.SetProperty(b => b.CreatedByUserId, GhostUser.Id).SetProperty(b => b.ParentBoulderId, (Guid?)null)
                .SetProperty(b => b.CustomRule, (string?)null).SetProperty(b => b.HoldColor, (string?)null)
                .SetProperty(b => b.FootColorOnly, (string?)null).SetProperty(b => b.Styles, default(Enums.BoulderStyle))
                .SetProperty(b => b.HoldTypes, default(Enums.BoulderHoldType)).SetProperty(b => b.HiddenStyles, default(Enums.BoulderStyle))
                .SetProperty(b => b.HiddenHoldTypes, default(Enums.BoulderHoldType)).SetProperty(b => b.SetOn, (DateOnly?)null)
                .SetProperty(b => b.PlanX, (double?)null).SetProperty(b => b.PlanY, (double?)null)
                .SetProperty(b => b.IsArchived, true),
            ct);
        if (removeNames)
        {
            await boulders.ExecuteUpdateAsync(
                s => s.SetProperty(b => b.Name, GymRemovalNames.Boulder).SetProperty(b => b.GradeLevelId, (Guid?)null), ct);
        }

        return clips;
    }

    // FOR UPDATE, which the key-share lock of a tick being logged waits for, and it for that one; in the order of the ids,
    // as "bring back all" locks them, so the two never wait for each other. SQLite has one writer at a time.
    private static async Task HoldAsync(BlocwerkDbContext db, IReadOnlyList<Guid> sectionIds, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlRawAsync(
                "SELECT 1 FROM \"Boulders\" WHERE \"WallId\" = ANY({0}) ORDER BY \"Id\" FOR UPDATE", [sectionIds.ToArray()], ct);
        }
    }

    public static Task DeleteUnloggedAsync(BlocwerkDbContext db, IReadOnlyList<Guid> sectionIds, CancellationToken ct) =>
        db.Boulders.IgnoreQueryFilters()
            .Where(b => sectionIds.Contains(b.WallId) && !db.Attempts.IgnoreQueryFilters().Any(a => a.BoulderId == b.Id))
            .ExecuteDeleteAsync(ct);
}
