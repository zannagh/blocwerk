// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text.Json;
using Blocwerk.Core.Access;
using Blocwerk.Core.Public;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The app's way to a visit: a caller with nothing asks for one on a boulder of a public wall and reads that visit's
/// comments with it. Any other wall or boulder is a 404, the switch off is the old refusal, and the request is counted
/// per address. Through authentication and the app's own authorization (<see cref="PublicReadPipeline"/>).
/// </summary>
public sealed class PublicVisitEndpointTests
{
    [Fact]
    public async Task ACallerWithNothing_GetsAVisit_ThatOpensThatVisitsComments()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await w.CommentAsync(w.Sharing, "Use the left heel");
        await using var server = await ServerAsync(w, PublicWallsSwitch.On, burst: 100);

        using var response = await server.Client.GetAsync($"/api/walls/{w.Harness.WallId}/boulders/{w.BoulderId}/visit");
        var visit = JsonSerializer.Deserialize<PublicVisitResponse>(await response.Content.ReadAsStringAsync(), JsonSerializerOptions.Web)!;
        using var comments = await server.Client.GetAsync(
            $"/api/walls/{w.Harness.WallId}/visits/{Uri.EscapeDataString(visit.Visit)}/boulders/{w.BoulderId}/comments");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.InRange(visit.ExpiresAt, DateTimeOffset.UtcNow.AddHours(3), DateTimeOffset.UtcNow.AddHours(5));
        Assert.NotNull(w.Visits.Open(visit.Visit, w.Harness.WallId));
        Assert.Equal(HttpStatusCode.OK, comments.StatusCode);
        Assert.Contains("Use the left heel", await comments.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADraft_AnotherWallsBoulder_AndAPrivateWall_AreAll404_AndTheSwitchOffIsTheOldRefusal()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var draft = await w.BoulderAsync(b => b.IsDraft = true);
        await using var on = await ServerAsync(w, PublicWallsSwitch.On, burst: 100);
        await using var off = await ServerAsync(w, PublicWallsSwitch.Off, burst: 100);

        using var onDraft = await on.Client.GetAsync($"/api/walls/{w.Harness.WallId}/boulders/{draft}/visit");
        using var elsewhere = await on.Client.GetAsync($"/api/walls/{Guid.NewGuid()}/boulders/{w.BoulderId}/visit");
        using var switchedOff = await off.Client.GetAsync($"/api/walls/{w.Harness.WallId}/boulders/{w.BoulderId}/visit");
        await w.SetPublicAsync(false);
        using var closed = await on.Client.GetAsync($"/api/walls/{w.Harness.WallId}/boulders/{w.BoulderId}/visit");

        Assert.Equal(HttpStatusCode.NotFound, onDraft.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, elsewhere.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, closed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, switchedOff.StatusCode);
    }

    [Fact]
    public async Task AnArchivedBoulder_AndAWallInUpdateMode_Are404()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var archived = await w.BoulderAsync(b => b.IsArchived = true);
        await using var server = await ServerAsync(w, PublicWallsSwitch.On, burst: 100);

        using var onArchived = await server.Client.GetAsync($"/api/walls/{w.Harness.WallId}/boulders/{archived}/visit");
        await using (var db = w.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.Harness.WallId).ExecuteUpdateAsync(u => u.SetProperty(x => x.UnderMaintenance, true));
        }

        using var updating = await server.Client.GetAsync($"/api/walls/{w.Harness.WallId}/boulders/{w.BoulderId}/visit");

        Assert.Equal(HttpStatusCode.NotFound, onArchived.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, updating.StatusCode);
    }

    [Fact]
    public async Task AskingForVisits_IsCountedPerAddress()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var server = await ServerAsync(w, PublicWallsSwitch.On, burst: 2);
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 3; i++)
        {
            using var response = await server.Client.GetAsync($"/api/walls/{w.Harness.WallId}/boulders/{w.BoulderId}/visit");
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
    }

    private static Task<PublicReadPipeline> ServerAsync(VisitorContentWorld w, PublicWallsSwitch publicWalls, int burst) =>
        PublicReadPipeline.StartAsync(
            publicWalls,
            services =>
            {
                w.AddServices(services, publicWalls, VisitorContentWorld.Nobody());
                services.AddSingleton(new PublicPageBucket(burst, TimeSpan.FromHours(1)));
                services.AddSingleton(new AnonymousReadRateLimiter());
            },
            app =>
            {
                app.MapPublicVisit();
                app.MapVisitorContent();
            });
}
