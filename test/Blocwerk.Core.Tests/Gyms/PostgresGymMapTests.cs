// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The gym map on a real PostgreSQL: two publishes at once.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresGymMapTests
{
    [PostgresFact]
    public async Task TwoPublishesAtOnce_GiveOneVersion_AndOneRefusal()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        var saved = await GymMapKit.MapsAs(h, w.Owner).SaveDraftAsync(
            w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId), GymMapKit.Section(Guid.NewGuid(), "Slab", 6)), 0);

        // The gym's row is held, so both publishes start before either ends.
        await using var blocker = h.CreateContext();
        await using var hold = await blocker.Database.BeginTransactionAsync();
        await blocker.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Gyms\" WHERE \"Id\" = {0} FOR UPDATE", w.GymId);
        var first = GymMapKit.MapsAs(h, w.Owner).PublishAsync(w.GymId, saved.Revision);
        var second = GymMapKit.MapsAs(h, w.Moderator).PublishAsync(w.GymId, saved.Revision);
        await Task.Delay(500);
        await hold.CommitAsync();
        var both = await Task.WhenAll(first, second);

        Assert.Single(both, p => p.Stored);
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.GymPlanVersions.CountAsync());
        Assert.Equal(["Cave", "Slab"], await GymMapKit.SectionNamesAsync(h, w.GymId));
    }
}
