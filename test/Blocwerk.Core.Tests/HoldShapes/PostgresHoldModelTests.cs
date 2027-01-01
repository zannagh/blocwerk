// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>On a real database: rows of one product and hold sent at the same moment can't both stand.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresHoldModelTests
{
    [PostgresFact]
    public async Task ASecondSharedShape_AndASecondOfOneWall_AreRefused()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await h.SeedWallAsync(holdCount: 0);
        var product = (await HoldProductServiceTests.Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug")).Id;

        foreach (Guid? wall in new Guid?[] { null, h.WallId })
        {
            var outcomes = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => AddAsync(h, product, wall)));

            Assert.Single(outcomes, added => added);
        }
    }

    private static async Task<bool> AddAsync(WallTestHarness h, Guid product, Guid? wall)
    {
        await using var db = h.CreateContext();
        db.HoldProductModels.Add(new HoldProductModel
        {
            ProductId = product, WallId = wall, ChangedByUserId = h.ActingUser.Id, FileName = $"{Guid.NewGuid():N}.glb", Sha256 = [1], Bytes = 1,
        });
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }
}
