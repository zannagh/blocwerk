// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// A share-link reader of the demo wall sees its tick counts and stars (the made-up climbers'), and its board; a
/// share-link reader of any other wall still sees none, and nobody on the demo gets drafts or anybody's own marks.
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
        Assert.DoesNotContain(built.Value.Document.Boulders, b => b.Draft == true || b.IsArchived);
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
    public async Task TheDemosKioskClass_GetsNoStats()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var built = await BouldersDocumentBuilder.BuildAsync(db, made.WallId, DocumentAudience.Kiosk, CancellationToken.None);

        Assert.All(built!.Value.Document.Boulders, b => Assert.Equal(BoulderStatsCounts.None, b.Stats));
    }

    [Fact]
    public void OnlyTheDemoWall_OpensStatsToAShareLink_AndNeverToAKiosk()
    {
        Assert.True(DocumentAudiences.SeesStats(DocumentAudience.Outsider, demoWall: true));
        Assert.False(DocumentAudiences.SeesStats(DocumentAudience.Outsider, demoWall: false));
        Assert.False(DocumentAudiences.SeesStats(DocumentAudience.Outsider));
        Assert.False(DocumentAudiences.SeesStats(DocumentAudience.Kiosk, demoWall: true));
        Assert.True(DocumentAudiences.SeesStats(DocumentAudience.Members));
        Assert.False(DocumentAudiences.SeesMine(DocumentAudience.Outsider));
        Assert.False(DocumentAudiences.SeesDrafts(DocumentAudience.Outsider));
    }

    [Fact]
    public async Task TheDemoLeaderboard_ListsTheMadeUpClimbers_AndNobodyElsesWall()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);
        var progression = new ProgressionService(h.DbContextFactory, h.CurrentUser, h.WallService, NullLogger<ProgressionService>.Instance);

        var board = await progression.GetDemoLeaderboardAsync(made.WallId, CancellationToken.None);

        var entry = Assert.Single(board);
        Assert.Equal("6B", entry.HardestSendGrade);
        Assert.False(entry.HasAvatar);
        Assert.Equal(0, entry.VolumeMinutes);
        Assert.DoesNotContain("Anna", entry.DisplayName);
        Assert.Empty(await progression.GetDemoLeaderboardAsync(h.WallId, CancellationToken.None));
    }

    [Fact]
    public async Task TheDemoLeaderboard_DoesNotListAHiddenAccount_EvenWithATickOnTheDemoWall()
    {
        using var h = new WallTestHarness();
        var source = await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);
        await using (var db = h.CreateContext())
        {
            db.HiddenAccountIds = [];
            var boulder = await db.Boulders.FirstAsync(b => b.WallId == made.WallId);
            db.Attempts.Add(new Attempt { BoulderId = boulder.Id, UserId = source.Hidden.Id, Type = AttemptType.Send });
            await db.SaveChangesAsync();
        }

        var progression = new ProgressionService(h.DbContextFactory, h.CurrentUser, h.WallService, NullLogger<ProgressionService>.Instance);

        var board = await progression.GetDemoLeaderboardAsync(made.WallId, CancellationToken.None);

        Assert.NotEmpty(board);
        Assert.DoesNotContain(board, e => e.UserId == source.Hidden.Id);
    }
}
