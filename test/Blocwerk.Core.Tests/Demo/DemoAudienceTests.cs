// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.DataDocs;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// A share-link reader of the demo wall sees its tick counts and stars, from the made-up climbers; a share-link reader of
/// any other wall still sees none, and the demo's own readers never get drafts or anybody's own marks.
/// </summary>
public sealed class DemoAudienceTests
{
    [Fact]
    public async Task TheDemosShareLinkReader_GetsCountsAndStars()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var built = await BouldersDocumentBuilder.BuildAsync(db, made.WallId, DocumentAudience.Outsider, CancellationToken.None);

        var main = built!.Value.Document.Boulders.Single(b => b.Name == "Crimp line");
        Assert.Equal((1, 1, 4.0), (main.Stats.Ascents, main.Stats.RatingCount, main.Stats.RatingAverage));
    }

    [Fact]
    public async Task AnyOtherWallsShareLinkReader_StillGetsNoStats()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);

        await using var db = h.CreateContext();
        var built = await BouldersDocumentBuilder.BuildAsync(db, h.WallId, DocumentAudience.Outsider, CancellationToken.None);

        var main = built!.Value.Document.Boulders.Single(b => b.Id == s.Published);
        Assert.Equal(BoulderStatsCounts.None, main.Stats);
    }

    [Fact]
    public void OnlyTheDemoWall_OpensStatsToAShareLink_AndNeverToAKiosk()
    {
        Assert.True(DocumentAudiences.SeesStats(DocumentAudience.Outsider, demoWall: true));
        Assert.False(DocumentAudiences.SeesStats(DocumentAudience.Outsider, demoWall: false));
        Assert.False(DocumentAudiences.SeesStats(DocumentAudience.Kiosk, demoWall: true));
        Assert.False(DocumentAudiences.SeesMine(DocumentAudience.Outsider));
        Assert.False(DocumentAudiences.SeesDrafts(DocumentAudience.Outsider));
    }

    [Fact]
    public async Task TheDemoLeaderboard_ListsTheMadeUpClimbers_AndNobodyElsesWall()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);
        var progression = new Blocwerk.Core.Services.ProgressionService(
            h.DbContextFactory, h.CurrentUser, h.WallService, NullLogger<Blocwerk.Core.Services.ProgressionService>.Instance);

        var board = await progression.GetDemoLeaderboardAsync(made.WallId, CancellationToken.None);

        var entry = Assert.Single(board);
        Assert.Equal("6B", entry.HardestSendGrade);
        Assert.DoesNotContain("Anna", entry.DisplayName);
        Assert.Empty(await progression.GetDemoLeaderboardAsync(h.WallId, CancellationToken.None));
    }
}
