// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// Text stored before the word filter is not refused when a form is saved again around it: only a value that differs
/// from what is stored is checked, on every edit the filter covers.
/// </summary>
public sealed class ProhibitedWordEditTests
{
    private const string Stored = "what a slut move";
    private const string Changed = "what a whore move";

    [Fact]
    public async Task ABoulderEdit_KeepsAStoredNameAndRule_ButRefusesANewOne()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Fine", null, [new BoulderHoldInput(holds[0].Id)]);
        await using (var seed = h.CreateContext())
        {
            await seed.Boulders.Where(b => b.Id == boulder.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(b => b.Name, Stored).SetProperty(b => b.CustomRule, Stored));
        }

        await h.BoulderService.ReviseBoulderAsync(boulder.Id, null, name: Stored, grade: "6A", customRule: Stored);

        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.ReviseBoulderAsync(boulder.Id, null, name: Changed));
        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.ReviseBoulderAsync(boulder.Id, null, customRule: Changed));
        await using var db = h.CreateContext();
        var saved = await db.Boulders.SingleAsync(b => b.Id == boulder.Id);
        Assert.Equal((Stored, Stored, "6A"), (saved.Name, saved.CustomRule, saved.Grade));
    }

    [Fact]
    public async Task AWallEdit_KeepsAStoredNameAndDescription_ButRefusesANewOne()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using (var seed = h.CreateContext())
        {
            await seed.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId)
                .ExecuteUpdateAsync(u => u.SetProperty(w => w.Name, Stored).SetProperty(w => w.Description, Stored));
        }

        await h.WallService.UpdateWallAsync(h.WallId, Stored, Stored, angle: 30);
        await h.WallService.UpdateSettingsAsync(h.WallId, new WallSettingsUpdate(Name: Stored, Description: Stored, Angle: 35));

        await Assert.ThrowsAsync<UserFacingException>(() => h.WallService.UpdateWallAsync(h.WallId, Stored, Changed));
        await Assert.ThrowsAsync<UserFacingException>(() => h.WallService.UpdateSettingsAsync(h.WallId, new WallSettingsUpdate(Name: Changed)));
        await using var db = h.CreateContext();
        var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId);
        Assert.Equal((Stored, Stored, 35), (wall.Name, wall.Description, wall.Angle));
    }

    [Fact]
    public async Task AHoldTypeAndAProductRename_KeepAStoredName_ButRefuseANewOne()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var type = await h.WallHoldTypes.AddAsync(h.WallId, "Kneebar pad");
        var products = HoldProductServiceTests.Service(h);
        var product = await products.EnsureAsync(h.WallId, "Euro Holds", "Jug");
        await using (var seed = h.CreateContext())
        {
            await seed.WallHoldTypes.Where(t => t.WallId == h.WallId && t.Flag == type.Flag)
                .ExecuteUpdateAsync(u => u.SetProperty(t => t.Name, "Slut"));
            await seed.HoldProducts.Where(p => p.Id == product.Id).ExecuteUpdateAsync(u => u.SetProperty(p => p.Name, "Slut"));
        }

        await h.WallHoldTypes.RenameAsync(h.WallId, type.Flag, "Slut");
        Assert.Equal("https://example.com/jug", (await products.UpdateAsync(product.Id, "Slut", "https://example.com/jug")).BuyUrl);

        await Assert.ThrowsAsync<UserFacingException>(() => h.WallHoldTypes.RenameAsync(h.WallId, type.Flag, "Whore"));
        await Assert.ThrowsAsync<UserFacingException>(() => products.UpdateAsync(product.Id, "Whore", null));
    }

    [Fact]
    public void AnUnchangedValue_PassesAfterTrimming_AndAClearedOneAlways()
    {
        Assert.True(ProhibitedWordList.AllowsChange($" {Stored} ", Stored));
        Assert.True(ProhibitedWordList.AllowsChange(null, Stored));
        Assert.False(ProhibitedWordList.AllowsChange(Changed, Stored));
        Assert.False(ProhibitedWordList.AllowsChange(Stored, null));
    }
}
