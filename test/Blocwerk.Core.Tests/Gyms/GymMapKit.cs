// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Map;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What the tests of a gym's map share: the service for one person and a few maps.</summary>
internal static class GymMapKit
{
    public static GymMapService MapsAs(WallTestHarness h, User? who, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        if (who is null)
        {
            current.GetCurrentUserAsync().Returns<User>(_ => throw new UnauthorizedAccessException("Not signed in"));
        }
        else
        {
            current.GetCurrentUserAsync().Returns(who);
        }

        return new GymMapService(h.DbContextFactory, current, NullLogger<GymMapService>.Instance, kiosk);
    }

    public static GymMapPoint[] Square(double x = 1, double y = 1, double side = 4) =>
        [new(x, y), new(x + side, y), new(x + side, y + side), new(x, y + side)];

    public static GymMapSection Section(Guid id, string? name = null, double x = 1) => new(id, name, Square(x));

    public static GymMapFloor Floor(params GymMapSection[] sections) => new(Guid.NewGuid(), "Ground floor", 20, 20, null, [], sections, []);

    public static GymMapDocument Map(params GymMapSection[] sections) => new([Floor(sections)]);

    /// <summary>Saves the map over whatever is there and publishes it.</summary>
    public static async Task<GymMapPublished> PublishAsync(WallTestHarness h, User who, Guid gymId, GymMapDocument map)
    {
        var maps = MapsAs(h, who);
        var saved = await maps.SaveDraftAsync(gymId, map, (await maps.DraftAsync(gymId)).Revision);
        return await maps.PublishAsync(gymId, saved.Revision);
    }

    public static async Task<GymPlan> PlanAsync(WallTestHarness h, Guid gymId)
    {
        await using var db = h.CreateContext();
        return await db.GymPlans.AsNoTracking().SingleAsync(p => p.GymId == gymId);
    }

    /// <summary>The names of the gym's sections, archived ones too.</summary>
    public static async Task<List<string>> SectionNamesAsync(WallTestHarness h, Guid gymId)
    {
        await using var db = h.CreateContext();
        return await db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId).Select(w => w.Name).OrderBy(n => n).ToListAsync();
    }
}
