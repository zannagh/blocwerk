// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The per-address read limit on a public wall, through the real pipeline: a caller with nothing and a signed-in stranger
/// both run into it, a member of the wall never does, and with the instance switch off a signed-in caller is not counted
/// at all, as before.
/// </summary>
public sealed class PublicReadRateLimitTests
{
    private const int Burst = 3;

    [Fact]
    public async Task ACallerWithNothing_HitsTheLimit_OnAPublicWall()
    {
        using var f = await FixtureAsync(caller: null);
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        var statuses = await ReadAsync(server, f, signedIn: false);

        Assert.Equal(Enumerable.Repeat(HttpStatusCode.OK, Burst).Append(HttpStatusCode.TooManyRequests).ToArray(), statuses);
    }

    [Fact]
    public async Task ASignedInStranger_HitsTheSameLimit_OnAPublicWall()
    {
        using var f = await FixtureAsync(new User { Identifier = "stranger@test", DisplayName = "Stranger" });
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        var statuses = await ReadAsync(server, f, signedIn: true);

        Assert.Equal(Enumerable.Repeat(HttpStatusCode.OK, Burst).Append(HttpStatusCode.TooManyRequests).ToArray(), statuses);
    }

    [Fact]
    public async Task ASignedInStranger_WithAShareToken_IsCountedToo_AsACallerWithNothingAndAShareTokenIs()
    {
        using var f = await FixtureAsync(new User { Identifier = "stranger@test", DisplayName = "Stranger" });
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);
        var path = $"/api/walls/{f.WallId}/docs?token={DataDocumentFixture.ShareToken}";

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i <= Burst; i++)
        {
            using var response = await server.Client.SendAsync(PublicReadPipeline.SignedIn(path));
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
        Assert.All(statuses.Take(Burst), s => Assert.Equal(HttpStatusCode.OK, s));
    }

    [Fact]
    public async Task ACallerWhoCannotBeResolved_IsCounted_NotFailed()
    {
        using var f = await FixtureAsync(caller: null);
        f.CurrentUser.GetCurrentUserAsync().Returns<Task<User>>(_ => throw new InvalidOperationException("database is away"));
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);
        var limiter = f.AnonymousLimiter;

        for (var i = 0; i < Burst; i++)
        {
            Assert.True(limiter.TryAcquire(null));
        }

        // The bucket is empty: the request is refused by the limiter, before the route could fail on the same error.
        using var response = await server.Client.SendAsync(PublicReadPipeline.SignedIn($"/api/walls/{f.WallId}/docs"));

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task AMember_OnTheirOwnWall_IsNeverCounted()
    {
        using var f = await FixtureAsync(caller: null);
        f.Caller = f.Harness.Owner;
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        var statuses = await ReadAsync(server, f, signedIn: true);

        Assert.All(statuses, s => Assert.Equal(HttpStatusCode.OK, s));
    }

    [Fact]
    public async Task WithTheSwitchOff_ASignedInCaller_IsNotCounted_AsBefore()
    {
        using var f = await FixtureAsync(new User { Identifier = "stranger@test", DisplayName = "Stranger" });
        f.PublicWalls = PublicWallsSwitch.Off;
        await using var server = await ServerAsync(f, PublicWallsSwitch.Off);

        var statuses = await ReadAsync(server, f, signedIn: true);

        // Not a member and no public walls: every read is the unknown wall's 404, and none is a 429.
        Assert.All(statuses, s => Assert.Equal(HttpStatusCode.NotFound, s));
    }

    private static async Task<List<HttpStatusCode>> ReadAsync(PublicReadPipeline server, DataDocumentFixture f, bool signedIn)
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i <= Burst; i++)
        {
            var path = $"/api/walls/{f.WallId}/docs";
            using var response = signedIn ? await server.Client.SendAsync(PublicReadPipeline.SignedIn(path)) : await server.Client.GetAsync(path);
            statuses.Add(response.StatusCode);
        }

        return statuses;
    }

    private static Task<PublicReadPipeline> ServerAsync(DataDocumentFixture f, PublicWallsSwitch publicWalls) =>
        PublicReadPipeline.StartAsync(publicWalls, f.AddServices, app => app.MapWallDocuments());

    // A public wall and a bucket of three that does not refill during the test.
    private static async Task<DataDocumentFixture> FixtureAsync(User? caller)
    {
        var f = new DataDocumentFixture();
        f.AnonymousLimiter.Dispose();
        f.AnonymousLimiter = new AnonymousReadRateLimiter(Burst, 1, TimeSpan.FromHours(1));
        await f.SeedAsync();
        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == f.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsPublic, true));
        }

        f.Caller = caller;
        return f;
    }
}
