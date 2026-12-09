// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Client.Views;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>A revise queued by the web while offline keeps the styles its form did not know.</summary>
public sealed class OfflineReviseStylesTests
{
    [Fact]
    public async Task AFormQueuedBeforeFingery_KeepsIt_AndACurrentFormCanSwitchItOff()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await h.BoulderService.CreateBoulderAsync(
            h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)], styles: BoulderStyle.Fingery | BoulderStyle.Power);
        var controller = new OfflineBouldersController(h.BoulderService, h.CurrentUser, h.WallHoldTypes);

        await controller.Revise(boulder.Id, Queued(BoulderStyle.Dynamic, known: null));
        Assert.Equal(BoulderStyle.Dynamic | BoulderStyle.Fingery, await StoredAsync(h, boulder.Id));

        await controller.Revise(boulder.Id, Queued(BoulderStyle.Dynamic, known: 1023));
        Assert.Equal(BoulderStyle.Dynamic, await StoredAsync(h, boulder.Id));
    }

    [Fact]
    public async Task AWallsOwnStyle_SurvivesAFormWithoutIt_AndAFormThatKnowsItCanSwitchItOff()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        const int slab = 1 << 16;
        await using (var db = h.CreateContext())
        {
            db.WallStyles.Add(new WallStyle { WallId = h.WallId, Flag = (BoulderStyle)slab, Name = "Slab" });
            await db.SaveChangesAsync();
        }

        var boulder = await h.BoulderService.CreateBoulderAsync(
            h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)], styles: (BoulderStyle)slab);
        var controller = new OfflineBouldersController(h.BoulderService, h.CurrentUser, h.WallHoldTypes);

        await controller.Revise(boulder.Id, Queued(BoulderStyle.Dynamic, known: 1023));
        Assert.Equal(BoulderStyle.Dynamic | (BoulderStyle)slab, await StoredAsync(h, boulder.Id));

        await controller.Revise(boulder.Id, Queued(BoulderStyle.Dynamic, known: 1023 | slab));
        Assert.Equal(BoulderStyle.Dynamic, await StoredAsync(h, boulder.Id));
    }

    [Fact]
    public void TheOfflineClient_FiltersByAWallsOwnStyle()
    {
        var document = new BouldersDocument(1, Guid.NewGuid(), [], [new BouldersDocumentStyle("Slab", 1 << 16, false)]);

        var styles = DocumentStyles.Of(document);

        Assert.Equal((BoulderStyle)(1 << 16), styles.FromNames(["Slab"]));
        Assert.Equal("Slab", Assert.Single(styles.Split((BoulderStyle)(1 << 16))).Label);
    }

    private static ReviseBoulderRequest Queued(BoulderStyle styles, int? known) => new()
    {
        Name = "B",
        Styles = (int)styles,
        KnownStyles = known,
        Holds = null,
    };

    private static async Task<BoulderStyle> StoredAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return (await db.Boulders.AsNoTracking().SingleAsync(b => b.Id == id)).Styles;
    }
}
