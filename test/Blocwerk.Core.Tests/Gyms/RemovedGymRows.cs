// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The stored values of every row that belongs to a gym or its sections, to see that nothing was written.</summary>
internal static class RemovedGymRows
{
    private static readonly JsonSerializerOptions Json = new() { ReferenceHandler = ReferenceHandler.IgnoreCycles };

    public static async Task<string> ReadAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return JsonSerializer.Serialize(
            new object[]
            {
                await db.Gyms.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                await db.Walls.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                await db.Boulders.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                await db.GymMembers.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.UserId).ToListAsync(),
                await db.GymInvitations.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                await db.GymClaims.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                await db.GymFavourites.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.UserId).ToListAsync(),
                await db.GymPlans.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.GymId).ToListAsync(),
                await db.GymBars.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                await db.GymLog.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                await db.SectionResetPlans.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.SectionId).ToListAsync(),
                await db.Attempts.IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                await db.BoulderHolds.IgnoreQueryFilters().CountAsync(),
                await db.BoulderComments.IgnoreQueryFilters().CountAsync(),
            },
            Json);
    }
}
