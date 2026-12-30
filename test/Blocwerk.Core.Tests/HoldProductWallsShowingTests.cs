// <copyright file="HoldProductWallsShowingTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>Which walls a change of a product shows on: every one with a live hold of it.</summary>
public sealed class HoldProductWallsShowingTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AHoldOnAPanelOfAnEarlierGeneration_CountsUntilANewerPhotoReplacesIt(bool replaced, bool shows)
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var product = await HoldProductServiceTests.Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");
        await using (var db = h.CreateContext())
        {
            var panel = new WallPanel { WallId = h.WallId, Col = 0, Row = 0, Generation = 0, Photo = [1], PhotoContentType = "image/jpeg" };
            db.WallPanels.Add(panel);
            if (replaced)
            {
                db.WallPanels.Add(new WallPanel { WallId = h.WallId, Col = 0, Row = 0, Generation = 1, Photo = [2], PhotoContentType = "image/jpeg" });
            }

            (await db.Walls.SingleAsync(w => w.Id == h.WallId)).CurrentGeneration = 1;
            var hold = await db.Holds.SingleAsync(x => x.Id == holds[0].Id);
            (hold.WallPanelId, hold.HoldProductId) = (panel.Id, product.Id);
            await db.SaveChangesAsync();
        }

        await using var after = h.CreateContext();
        var walls = await HoldProductQueries.WallsShowingAsync(after, [product.Id]);

        Assert.Equal(shows, walls.Contains(h.WallId));
    }
}
