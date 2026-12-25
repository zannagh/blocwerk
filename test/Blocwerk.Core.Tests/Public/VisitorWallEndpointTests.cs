// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text.Json;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Blocwerk.Core.Tests.Public.PublicWallKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// What an app without an account reads of a public wall's people: the same as the wall page and the boulder page show a
/// visitor, under names that are new in every answer. Through authentication and the app's own authorization.
/// </summary>
public sealed class VisitorWallEndpointTests
{
    private const int Answers = 60;

    private static readonly DateTimeOffset Yesterday = DateTimeOffset.UtcNow.AddDays(-1);

    private static readonly GuestNameParts Parts = new(new FixedPartitionKey(1));

    [Fact]
    public async Task ACallerWithNothing_ReadsActivityAndMembers_AndNobodyWhoDoesNotShareIsNamed()
    {
        using var w = await ClimbedAsync();
        await using var server = await ServerAsync(w);

        using var response = await server.Client.GetAsync(Wall(w));
        var text = await response.Content.ReadAsStringAsync();
        var wall = Read<VisitorWallResponse>(text);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal([w.Sharing.Name], wall.Members);
        Assert.Equal(2, wall.Activity.Count);
        Assert.Equal(w.Sharing.Name, Assert.Single(wall.Activity, a => !a.MadeUp).Name);
        var unnamed = Assert.Single(wall.Activity, a => a.MadeUp);
        Assert.Equal(("AttemptLogged", "Flash", "6B"), (unnamed.Type, unnamed.Tick, unnamed.Grade));
        Assert.Equal(DateOnly.FromDateTime(Yesterday.UtcDateTime), unnamed.On);
        Assert.Equal("NoGeometry", wall.View3D);
        AssertNothingOf(w, text);
    }

    [Fact]
    public async Task TheLeaderboard_IsThereOnlyWhereTheOwnerSwitchedItOn_WithTheNamesOfTheActivity()
    {
        using var w = await ClimbedAsync();
        await using var server = await ServerAsync(w);

        var before = await server.Client.GetStringAsync(Wall(w));
        Assert.True(await Service(w.Harness).ShowLeaderboardAsync(w.Harness.WallId, true));
        var after = await server.Client.GetStringAsync(Wall(w));
        var wall = Read<VisitorWallResponse>(after);

        Assert.DoesNotContain("leaderboard", before, StringComparison.Ordinal);
        Assert.Equal(2, wall.Leaderboard!.Count);
        Assert.Equal(Assert.Single(wall.Activity, a => a.MadeUp).Name, Assert.Single(wall.Leaderboard, r => r.MadeUp).Name);
        Assert.All(wall.Leaderboard, r => Assert.True(r.Score > 0 && r.HardestSend == "6B"));
        AssertNothingOf(w, after);
    }

    [Fact]
    public async Task EveryAnswer_HasOtherMadeUpNames()
    {
        using var w = await ClimbedAsync();
        await using var server = await ServerAsync(w);
        var names = new HashSet<string>();

        for (var i = 0; i < 8; i++)
        {
            names.Add(Assert.Single(Read<VisitorWallResponse>(await server.Client.GetStringAsync(Wall(w))).Activity, a => a.MadeUp).Name);
        }

        Assert.True(names.Count > 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HoweverOftenAnAppAsks_OnlyTheNamesOfTheWallsPartComeUp(bool boulder)
    {
        using var w = await ClimbedAsync();
        await using var server = await ServerAsync(w);
        await using var db = w.Harness.CreateContext();
        var part = await Parts.OfAsync(db, w.Harness.WallId);
        var names = new HashSet<string>();

        for (var i = 0; i < Answers; i++)
        {
            var text = await server.Client.GetStringAsync(boulder ? Boulder(w, w.BoulderId) : Wall(w));
            var rows = boulder ? Read<VisitorBoulderResponse>(text).Activity : Read<VisitorWallResponse>(text).Activity;
            names.Add(Assert.Single(rows, a => a.MadeUp).Name);
        }

        var parted = names.Select(n => n.Split(' ', 2)).ToList();
        Assert.True(parted.Select(n => n[0]).Distinct().Count() > 5, "the names are drawn anew");
        Assert.All(parted, n => Assert.Contains(n[0], part.First));
        Assert.All(parted, n => Assert.Contains(n[1], part.Last));
    }

    /// <summary>A climb that shows at once would tell who is at the wall right now.</summary>
    [Fact]
    public async Task AClimbOfToday_OfSomebodyUnnamed_IsNotThereYet()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ClimbAsync(w, w.Hidden, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        await using var server = await ServerAsync(w);

        Assert.Empty(Read<VisitorWallResponse>(await server.Client.GetStringAsync(Wall(w))).Activity);
    }

    [Theory]
    [InlineData("{ \"version\": 1 }", "Ok")]
    [InlineData("{ \"version\": 99 }", "InvalidGeometry")]
    [InlineData("no json", "InvalidGeometry")]
    public async Task TheWall_SaysWhetherIts3DPageHasSomethingToShow(string model, string status)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using (var db = w.Harness.CreateContext())
        {
            db.WallGeometryModels.Add(new WallGeometryModel { WallId = w.Harness.WallId, IsActive = true, Json = model, Source = "test" });
            await db.SaveChangesAsync();
        }

        await using var server = await ServerAsync(w);

        Assert.Equal(status, Read<VisitorWallResponse>(await server.Client.GetStringAsync(Wall(w))).View3D);
    }

    [Fact]
    public async Task ABouldersComments_AreReadAsOnItsPage_WithoutTheNamesOfPeopleWhoDoNotShare()
    {
        using var w = await ClimbedAsync();
        await w.CommentAsync(w.Sharing, $"Ask {w.Hidden.DisplayName} for the heel");
        await w.CommentAsync(w.Hidden, "Left heel first");
        await using var server = await ServerAsync(w);

        var text = await server.Client.GetStringAsync(Boulder(w, w.BoulderId));
        var boulder = Read<VisitorBoulderResponse>(text);

        Assert.Equal(2, boulder.Comments.Count);
        Assert.Equal((w.Sharing.Name, false), (boulder.Comments[0].Name, boulder.Comments[0].MadeUp));
        Assert.Equal(("Left heel first", true), (boulder.Comments[1].Text, boulder.Comments[1].MadeUp));
        Assert.Equal(boulder.Comments[1].Name, Assert.Single(boulder.Activity, a => a.MadeUp).Name);
        AssertNothingOf(w, text);
    }

    /// <summary>Whoever was never told that visitors read comments has none there, and nothing says that there is one.</summary>
    [Fact]
    public async Task ACommentOfSomebodyWhoWasNotTold_LeavesNoTrace()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddDays(-2), told: false);
        await w.CommentAsync(w.Hidden, "Left heel first");
        await using var server = await ServerAsync(w);

        Assert.Empty(Read<VisitorBoulderResponse>(await server.Client.GetStringAsync(Boulder(w, w.BoulderId))).Comments);
    }

    [Fact]
    public async Task APrivateWall_OneInUpdateMode_AndBouldersAVisitorDoesNotSee_AreAll404()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var draft = await w.BoulderAsync(b => b.IsDraft = true);
        var archived = await w.BoulderAsync(b => b.IsArchived = true);
        var reported = await w.BoulderAsync(_ => { });
        await ReportAsync(w, reported);
        await using var server = await ServerAsync(w);

        foreach (var boulder in new[] { draft, archived, reported, Guid.NewGuid() })
        {
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(server, Boulder(w, boulder)));
        }

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(server, Boulder(w, w.BoulderId)));
        await UpdatingAsync(w, true);
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(server, Wall(w)));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(server, Boulder(w, w.BoulderId)));
        await UpdatingAsync(w, false);
        await w.SetPublicAsync(false);
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(server, Wall(w)));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(server, Boulder(w, w.BoulderId)));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(server, $"/api/walls/{Guid.NewGuid()}/visitor"));
    }

    [Fact]
    public async Task WithTheSwitchOff_ItIsTheOldRefusal_AndReadsAreCountedPerAddress()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var off = await ServerAsync(w, PublicWallsSwitch.Off);
        await using var on = await ServerAsync(w, burst: 2);

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(off, Wall(w)));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(off, Boulder(w, w.BoulderId)));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(on, Wall(w)));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(on, Boulder(w, w.BoulderId)));
        Assert.Equal(HttpStatusCode.TooManyRequests, await StatusAsync(on, Wall(w)));
    }

    private static string Wall(VisitorContentWorld w) => $"/api/walls/{w.Harness.WallId}/visitor";

    private static string Boulder(VisitorContentWorld w, Guid boulder) => $"/api/walls/{w.Harness.WallId}/boulders/{boulder}/visitor";

    private static T Read<T>(string text) => JsonSerializer.Deserialize<T>(text, JsonSerializerOptions.Web)!;

    private static void AssertNothingOf(VisitorContentWorld w, string text)
    {
        Assert.DoesNotContain(w.Hidden.DisplayName, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(w.Hidden.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(w.Sharing.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private-", text, StringComparison.Ordinal);
    }

    private static async Task<HttpStatusCode> StatusAsync(PublicReadPipeline server, string path)
    {
        using var response = await server.Client.GetAsync(path);
        return response.StatusCode;
    }

    // One member who shares and one who does not, each with a climb from yesterday on a boulder with a grade.
    private static async Task<VisitorContentWorld> ClimbedAsync()
    {
        var w = await VisitorContentWorld.CreateAsync();
        await using (var db = w.Harness.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, "6B"));
        }

        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddDays(-3));
        await GuestKit.ClimbAsync(w, w.Hidden, Yesterday, Yesterday);
        await GuestKit.ClimbAsync(w, w.Sharing, Yesterday, Yesterday);
        return w;
    }

    private static async Task ReportAsync(VisitorContentWorld w, Guid boulder)
    {
        await using var db = w.Harness.CreateContext();
        db.Add(new ContentReport { WallId = w.Harness.WallId, TargetKind = ReportTargetKind.Boulder, TargetId = boulder, ReporterId = w.Harness.Owner.Id });
        await db.SaveChangesAsync();
    }

    private static async Task UpdatingAsync(VisitorContentWorld w, bool on)
    {
        await using var db = w.Harness.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.Harness.WallId).ExecuteUpdateAsync(u => u.SetProperty(x => x.UnderMaintenance, on));
    }

    private static Task<PublicReadPipeline> ServerAsync(VisitorContentWorld w, PublicWallsSwitch? publicWalls = null, int burst = 100) =>
        PublicReadPipeline.StartAsync(
            publicWalls ?? PublicWallsSwitch.On,
            services =>
            {
                w.AddServices(services, publicWalls ?? PublicWallsSwitch.On, VisitorContentWorld.Nobody());
                services.AddSingleton(new PublicPageBucket(burst, TimeSpan.FromHours(1)));
                services.AddSingleton(new AnonymousReadRateLimiter());
                services.AddSingleton(Parts);
            },
            app => app.MapVisitorWall());
}
