// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>An upload whose hold detection overlaps a promote saves its holds on the generation the promote brought live.</summary>
public class UploadPromoteRaceTests
{
    [Fact]
    public async Task APromoteDuringDetection_TheNewHoldsJoinTheNewGeneration()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var newer = Guid.Empty;
        f.Harness.HoldDetection.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>())
            .Returns(async _ =>
            {
                // The promote lands after the upload read the wall row and before its locked save.
                newer = await PromoteToGenerationOneAsync(f);
                return new List<DetectedHold> { new(0.6, 0.6, 0.02, null, 0.9) };
            });

        await f.Harness.WallService.UploadPhotoAsync(f.Harness.WallId, PanelCropFixture.Jpeg(200, 150), "image/jpeg");

        await using var db = f.Harness.CreateContext();
        var detected = await db.Holds.AsNoTracking().SingleAsync(h => h.WallId == f.Harness.WallId && h.X == 0.6);
        Assert.Equal(1, detected.Generation);
        Assert.Equal(newer, detected.WallPanelId);
        var current = await f.Harness.WallService.GetHoldsForGenerationAsync(f.Harness.WallId, 1);
        Assert.Contains(current, h => h.Id == detected.Id);
    }

    private static async Task<Guid> PromoteToGenerationOneAsync(PanelCropFixture f)
    {
        await using var db = f.Harness.CreateContext();
        var panel = new WallPanel
        {
            WallId = f.Harness.WallId,
            Col = 0,
            Row = 0,
            Generation = 1,
            Photo = PanelCropFixture.Jpeg(40, 30),
            PhotoContentType = "image/jpeg",
        };
        db.WallPanels.Add(panel);
        (await db.Walls.SingleAsync(w => w.Id == f.Harness.WallId)).CurrentGeneration = 1;
        await db.SaveChangesAsync();
        return panel.Id;
    }
}
