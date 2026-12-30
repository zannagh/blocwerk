// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Pages.Sessions;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The reader's own climbs on a gym's page: right below the grades, the newest few first.</summary>
public sealed class GymClimbsTests
{
    [Fact]
    public async Task TheClimbs_StandAboveTheWalls_TheNewestFive_UntilMoreIsAskedFor()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId)).GymId = gymId;
            await db.SaveChangesAsync();
        }

        foreach (var grade in new[] { "4", "5", "6A", "6B", "6C", "7A" })
        {
            await GymKit.AscentsAs(h, sam).LogAsync(gymId, grade, AttemptType.Send);
        }

        var kit = await GymPageKit.RenderAsync<GymPage>(h, sam, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId });

        int At(string id) => kit.Html.IndexOf($"id=\"{id}\"", StringComparison.Ordinal);
        // The climbs and the walls stand on the page about the gym, the grades on the one after it.
        Assert.True(At("gym-climbs") > 0 && At("gym-climbs") < At("gym-walls") && At("gym-walls") < At("gym-log"));
        Assert.Contains(">Show more</button>", kit.Html, StringComparison.Ordinal);
        var climbs = kit.The<GymClimbs>();
        Assert.Equal(["7A", "6C", "6B", "6A", "5"], climbs.Listed.Select(c => c.Grade));
        climbs.ShowAll();
        Assert.Equal(6, climbs.Listed.Count);
    }
    [Fact]
    public async Task AClimbLoggedOrTakenBackOnThePage_ChangesTheListBelow()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);

        await GymPageKit.RenderAsync<GymPage>(h, sam, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId }, whileOpen: async kit =>
        {
            var (logger, climbs) = (kit.The<GradeLogger>(), kit.The<GymClimbs>());
            Assert.Empty(climbs.Listed);

            await logger.LogAsync(new GradeTick("6A", AttemptType.Send));
            await UntilAsync(() => climbs.Listed.Count == 1);
            Assert.Equal("6A", Assert.Single(climbs.Listed).Grade);

            await logger.UndoAsync();
            await UntilAsync(() => climbs.Listed.Count == 0);
            Assert.Empty(climbs.Listed);
        });
    }

    // The page reads its list again on its own, after the tap has been answered.
    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++)
        {
            await Task.Delay(50);
        }
    }
}
