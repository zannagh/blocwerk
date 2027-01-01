// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.DeviceLinks;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Core.Tests.Moderation;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Core.Tests.View3DSessions;
using Blocwerk.Core.Visits;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Access;

/// <summary>On a real database: with one left, somebody who asks several times at the same moment gets exactly one.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresPersonLimitTests
{
    private const int AtOnce = 8;

    [PostgresFact]
    public async Task RequestsToJoinWalls()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await h.SeedWallAsync(holdCount: 0);
        var person = await AccessRequestKit.StrangerAsync(h, "anna");
        var walls = new List<Guid>();
        for (var i = 0; i < AccessRequestRules.NewPerAccountPerDay - 1 + AtOnce; i++)
        {
            walls.Add(await AccessRequestKit.PublicWallAsync(h));
        }

        foreach (var wall in walls.Take(AccessRequestRules.NewPerAccountPerDay - 1))
        {
            await AccessRequestKit.ServiceAs(h, person).RequestAsync(wall, null, null, showsAccount: true);
        }

        await OnlyOneAsync<AccessRequestLimitException>(i =>
            AccessRequestKit.ServiceAs(h, person).RequestAsync(walls[AccessRequestRules.NewPerAccountPerDay - 1 + i], null, null, showsAccount: true));

        Assert.Equal(AccessRequestRules.NewPerAccountPerDay, (await AccessRequestKit.RowsAsync(h)).Count);
    }

    /// <summary>All of them report the same comment, so the others get the one that was filed.</summary>
    [PostgresFact]
    public async Task Reports()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = await h.AddMemberAsync("guest@test", WallRole.Guest);
        await using (var db = h.CreateContext())
        {
            db.ContentReports.AddRange(Enumerable.Range(1, ContentReportService.DailyLimit - 1).Select(_ => new ContentReport
            {
                ReporterId = h.ActingUser.Id, WallId = h.WallId, TargetKind = ReportTargetKind.Boulder, TargetId = Guid.NewGuid(),
            }));
            await db.SaveChangesAsync();
        }

        var filed = await Task.WhenAll(Enumerable.Range(0, AtOnce).Select(_ => Task.Run(() =>
            ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(s.CommentId)))));

        Assert.Single(filed.Select(r => r.Id).Distinct());
        await using var after = h.CreateContext();
        Assert.Equal(ContentReportService.DailyLimit, await after.ContentReports.CountAsync(r => r.ReporterId == h.ActingUser.Id));
    }

    [PostgresFact]
    public async Task VisitorLinks()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await h.SeedWallAsync(holdCount: 0);
        await OneLeftAsync(WallVisitService.HourlyLimit, () => Visits(h).CreateAsync(h.WallId));

        await OnlyOneAsync<VisitLinkLimitException>(_ => Visits(h).CreateAsync(h.WallId));

        await using var db = h.CreateContext();
        Assert.Equal(WallVisitService.HourlyLimit, await db.WallVisitLinks.CountAsync());
    }

    [PostgresFact]
    public async Task CodesThatLinkAPhone()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await h.SeedWallAsync(holdCount: 0);
        var request = new DeviceLinkRequest("state-0123456789abcdef", DeviceLinkPkce.Challenge(new string('v', 64)), "Test iPhone");
        var links = new DeviceLinkService(h.DbContextFactory, h.ApiKeyService, NullLogger<DeviceLinkService>.Instance);
        await OneLeftAsync(DeviceLinkPolicy.MaxLiveCodes, () => links.CreateCodeAsync(h.Owner.Id, request));

        await OnlyOneAsync<DeviceLinkLimitException>(_ => links.CreateCodeAsync(h.Owner.Id, request));

        await using var db = h.CreateContext();
        Assert.Equal(DeviceLinkPolicy.MaxLiveCodes, await db.DeviceLinkCodes.CountAsync());
    }

    [PostgresFact]
    public async Task ViewsIn3D()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var f = await View3DSessionFixture.CreateAsync(h);
        await OneLeftAsync(View3DSessionStore.MaxLiveSessions, () => f.CreateAsync());

        await OnlyOneAsync<View3DSessionLimitException>(_ => f.CreateAsync());

        await using var db = h.CreateContext();
        Assert.Equal(View3DSessionStore.MaxLiveSessions, await db.WallVisitLinks.CountAsync());
    }

    [PostgresFact]
    public async Task OwnedWalls()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await h.SeedWallAsync(holdCount: 0); // the owner owns one wall
        var walls = new WallService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance,
            creationOptions: new WallCreationOptions { MaxOwnedPerUser = 2 });

        await OnlyOneAsync<UserFacingException>(i => walls.CreateWallAsync($"Wall {i}", null));

        await using var db = h.CreateContext();
        Assert.Equal(2, await db.Walls.IgnoreQueryFilters().CountAsync(w => w.OwnerId == h.Owner.Id));
    }

    [PostgresFact]
    public async Task GymsAdded()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var sam = await GymKit.AccountAsync(h, "sam");
        for (var i = 0; i < 2; i++)
        {
            await GymKit.ServiceAs(h, sam).CreateAsync(GymKit.Draft with { Name = $"Own {i}" });
        }

        await OnlyOneAsync<GymLimitException>(i => GymKit.ServiceAs(h, sam).CreateAsync(GymKit.Draft with { Name = $"Third {i}" }));

        await using var db = h.CreateContext();
        Assert.Equal(3, await db.Gyms.CountAsync(g => g.OwnerId == sam.Id));
    }

    [PostgresFact]
    public async Task OneGymUnderOneName()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var people = new List<User>();
        for (var i = 0; i < AtOnce; i++)
        {
            people.Add(await GymKit.AccountAsync(h, $"climber{i}"));
        }

        await OnlyOneAsync<GymTwinException>(i => GymKit.ServiceAs(h, people[i]).CreateAsync(GymKit.Draft));
    }

    [PostgresFact]
    public async Task RequestsForAWall()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await h.SeedWallAsync(holdCount: 0);
        var allowances = WallRequestTests.ServiceAs(h, h.Owner, cap: 1);

        await OnlyOneAsync<UserFacingException>(_ => WallRequestTests.ServiceAs(h, h.Owner, cap: 1).AskAsync("A cellar board."));

        Assert.Equal(1, (await allowances.MineAsync()).HomeWalls);
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.WallRequests.CountAsync());
    }

    [PostgresFact]
    public async Task RunnersFor3D()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        using var f = await RunnerFixture.CreateAsync(h);
        var max = f.Queue.Options.MaxRunnersPerUser;
        await OneLeftAsync(max, () => Runners(h, f).CreateAsync(h.WallId, "gpu"));

        await OnlyOneAsync<UserFacingException>(_ => Runners(h, f).CreateAsync(h.WallId, "gpu"));

        await using var db = h.CreateContext();
        Assert.Equal(max, await db.GpuRunners.CountAsync(r => r.OwnerUserId == h.Owner.Id));
    }

    private static WallVisitService Visits(WallTestHarness h) => new(h.DbContextFactory, h.CurrentUser, NullLogger<WallVisitService>.Instance);

    private static GpuRunnerService Runners(WallTestHarness h, RunnerFixture f) =>
        new(h.DbContextFactory, h.CurrentUser, f.Queue, f.NewRecognitionQueue(), NullLogger<GpuRunnerService>.Instance);

    private static async Task OneLeftAsync(int limit, Func<Task> add)
    {
        for (var i = 0; i < limit - 1; i++)
        {
            await add();
        }
    }

    private static async Task OnlyOneAsync<TLimit>(Func<int, Task> add)
        where TLimit : Exception
    {
        var refusals = await Task.WhenAll(Enumerable.Range(0, AtOnce).Select(i => Task.Run(() => Record.ExceptionAsync(() => add(i)))));

        Assert.Single(refusals, r => r is null);
        Assert.All(refusals.Where(r => r is not null), r => Assert.IsAssignableFrom<TLimit>(r));
    }
}
