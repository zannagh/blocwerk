// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/walls/{w}/generations/{g}/panels</c>: the wall's panels as they were at a generation, for the wall's
/// members (guests included); everything else is a bare 404.
/// </summary>
public sealed class DeviceGenerationPanelsTests
{
    private static readonly byte[] OldPhoto = [1, 9, 9];

    [Fact]
    public async Task AMemberAndAGuest_GetPerCellTheNewestPanelAtOrBelowTheGeneration()
    {
        using var h = new WallTestHarness();
        var (oldCentre, newCentre, right) = await SeedPanelsAsync(h);

        var then = Panels(await GetAsync(h, h.WallId, GenerationReadScenario.Current - 1));
        Assert.Equal(GenerationReadScenario.Current - 1, then.Generation);
        Assert.Equal(new[] { oldCentre, right }, then.Panels.Select(p => p.Id));
        var centre = then.Panels[0];
        Assert.Equal((0, 0, GenerationReadScenario.Current - 1), (centre.Col, centre.Row, centre.Generation));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(OldPhoto)), centre.Sha);
        Assert.Equal("image/png", centre.Type);
        Assert.Equal((1, 0, 1, "image/jpeg"), (then.Panels[1].Col, then.Panels[1].Row, then.Panels[1].Generation, then.Panels[1].Type));

        var now = Panels(await GetAsync(h, h.WallId, GenerationReadScenario.Current));
        Assert.Equal(new[] { newCentre, right }, now.Panels.Select(p => p.Id));

        h.ActingUser = await h.AddMemberAsync("guest@test", WallRole.Guest);
        Assert.Equal(new[] { oldCentre, right }, Panels(await GetAsync(h, h.WallId, GenerationReadScenario.Current - 1)).Panels.Select(p => p.Id));
    }

    [Fact]
    public async Task TheAssetRoute_FindsASupersededPanelsPhotoByTheShaTheReadNames()
    {
        using var h = new WallTestHarness();
        var (oldCentre, _, _) = await SeedPanelsAsync(h);
        var sha = Panels(await GetAsync(h, h.WallId, GenerationReadScenario.Current - 1)).Panels[0].Sha;

        await using var db = h.CreateContext();
        var asset = await AssetBlobLookups.PanelAsync(db, h.WallId, Convert.FromHexString(sha!), default);
        Assert.Equal((AssetKind.Panel, oldCentre, "image/png"), (asset!.Kind, asset.RowId, asset.ContentType));
        Assert.Null(await AssetBlobLookups.PanelAsync(db, Guid.NewGuid(), Convert.FromHexString(sha!), default));
    }

    [Fact]
    public async Task AGenerationBeforeAnyPanel_IsAnEmptyList()
    {
        using var h = new WallTestHarness();
        await SeedPanelsAsync(h);

        Assert.Empty(Panels(await GetAsync(h, h.WallId, 0)).Panels);
    }

    [Fact]
    public async Task AGenerationTheWallNeverHad_AnotherWall_AndAnOutsider_Are404()
    {
        using var h = new WallTestHarness();
        await SeedPanelsAsync(h);

        Assert.IsType<NotFoundResult>(await GetAsync(h, h.WallId, -1));
        Assert.IsType<NotFoundResult>(await GetAsync(h, h.WallId, GenerationReadScenario.Current + 1));
        Assert.IsType<NotFoundResult>(await GetAsync(h, Guid.NewGuid(), GenerationReadScenario.Current));

        await GenerationReadScenario.ActAsOutsiderAsync(h);
        Assert.IsType<NotFoundResult>(await GetAsync(h, h.WallId, GenerationReadScenario.Current - 1));
    }

    private static Task<IActionResult> GetAsync(WallTestHarness h, Guid wallId, int generation) =>
        GenerationReadScenario.Controller(h).GetPanels(wallId, generation, GenerationReadScenario.Panels(h), default);

    private static DeviceGenerationPanels Panels(IActionResult result) =>
        Assert.IsType<DeviceGenerationPanels>(Assert.IsType<OkObjectResult>(result).Value);

    /// <summary>
    /// A centre panel photographed at generation 2 and again at 3, a right panel from generation 1, and a capture that
    /// is staged but not promoted.
    /// </summary>
    private static async Task<(Guid OldCentre, Guid NewCentre, Guid Right)> SeedPanelsAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0, generation: GenerationReadScenario.Current);
        await using var db = h.CreateContext();
        var oldCentre = new WallPanel
        {
            WallId = h.WallId, Col = 0, Row = 0, Photo = OldPhoto, PhotoContentType = "image/png", Generation = GenerationReadScenario.Current - 1,
        };
        var newCentre = new WallPanel { WallId = h.WallId, Col = 0, Row = 0, Photo = [2], PhotoContentType = "image/jpeg", Generation = GenerationReadScenario.Current };
        var right = new WallPanel { WallId = h.WallId, Col = 1, Row = 0, Photo = [3], Generation = 1 };
        var staged = new WallPanel { WallId = h.WallId, Col = 2, Row = 0, StagedPhoto = [4], Generation = 1 };
        db.WallPanels.AddRange(oldCentre, newCentre, right, staged);
        await db.SaveChangesAsync();
        return (oldCentre.Id, newCentre.Id, right.Id);
    }
}
