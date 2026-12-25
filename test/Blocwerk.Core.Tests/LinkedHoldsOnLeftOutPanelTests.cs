// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Linked holds after a wall update that re-shot only the centre: the neighbour's panel and holds are live at their older
/// generation. They are one physical hold with the centre's still, so an edit and the wall's sync reach them.
/// </summary>
public sealed class LinkedHoldsOnLeftOutPanelTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEdit_ReachesTheLinkedHold_BothWays(bool editTheNewer)
    {
        using var f = await LinkedHoldSyncFixture.CreateAsync();
        var (centre, neighbour) = await SeedAsync(f);
        var (edited, other) = editTheNewer ? (centre, neighbour) : (neighbour, centre);

        await f.EditAsync(edited, e => e with { IsOnKickboard = true });

        Assert.True((await f.GetAsync(other)).IsOnKickboard);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheSync_FillsTheLinkedHold_BothWays(bool newerHasIt)
    {
        using var f = await LinkedHoldSyncFixture.CreateAsync();
        var (centre, neighbour) = await SeedAsync(f);
        var (source, other) = newerHasIt ? (centre, neighbour) : (neighbour, centre);
        await f.SetAsync(source, h => h.IsOnKickboard = true);

        await f.SyncAsync();

        Assert.True((await f.GetAsync(other)).IsOnKickboard);
    }

    [Theory]
    [InlineData("replaced")]
    [InlineData("staged")]
    public async Task AHoldThatIsNotLive_IsLeftAlone(string which)
    {
        using var f = await LinkedHoldSyncFixture.CreateAsync();
        var (centre, _) = await SeedAsync(f);
        var other = which == "replaced"
            ? await f.AddHoldAsync(await PanelIdAsync(f, generation: 0, col: 0))
            : await f.AddHoldAsync(await StagedPanelAsync(f), h => h.Generation = 2);
        await f.LinkAsync(centre, other);

        await f.EditAsync(centre, e => e with { IsOnKickboard = true });
        await f.SyncAsync();

        Assert.False((await f.GetAsync(other)).IsOnKickboard);
    }

    /// <summary>The wall at generation 1: the centre re-shot, its old row still there, the neighbour as it was.</summary>
    private static async Task<(Guid Centre, Guid Neighbour)> SeedAsync(LinkedHoldSyncFixture f)
    {
        await f.AddPanelAsync(0, 0);
        var neighbour = await f.AddPanelAsync(1, 0);
        var newer = new WallPanel { WallId = f.WallId, Col = 0, Row = 0, Generation = 1, Photo = [4], PhotoContentType = "image/jpeg" };
        await using (var db = await f.Journalling.CreateDbContextAsync())
        {
            db.WallPanels.Add(newer);
            await db.SaveChangesAsync();
            await db.Walls.Where(w => w.Id == f.WallId).ExecuteUpdateAsync(s => s.SetProperty(w => w.CurrentGeneration, 1));
        }

        var a = await f.AddHoldAsync(newer.Id, h => h.Generation = 1);
        var b = await f.AddHoldAsync(neighbour);
        await f.LinkAsync(a, b);
        return (a, b);
    }

    private static async Task<Guid> PanelIdAsync(LinkedHoldSyncFixture f, int generation, int col)
    {
        await using var db = await f.Journalling.CreateDbContextAsync();
        return await db.WallPanels.Where(p => p.WallId == f.WallId && p.Generation == generation && p.Col == col).Select(p => p.Id).SingleAsync();
    }

    private static async Task<Guid> StagedPanelAsync(LinkedHoldSyncFixture f)
    {
        await using var db = await f.Journalling.CreateDbContextAsync();
        var panel = new WallPanel { WallId = f.WallId, Col = 1, Row = 0, Generation = 2, StagedPhoto = [1], StagedPhotoContentType = "image/jpeg" };
        db.WallPanels.Add(panel);
        await db.SaveChangesAsync();
        return panel.Id;
    }
}
