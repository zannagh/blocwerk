// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// A kiosk tablet and a visit-link cookie are each bound to one wall. On that wall their document reads pass the
/// per-address read limit uncounted, as before public walls; on any other wall (a public one they may read like anybody)
/// they are counted like anybody. Through the real pipeline.
/// </summary>
public sealed class SessionWallReadLimitTests
{
    private const int Burst = 3;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASessionOfAnotherWall_IsCounted_OnAPublicWall(bool kiosk)
    {
        using var f = await FixtureAsync();
        Bind(f, kiosk, f.OtherWallId);
        await using var server = await ServerAsync(f);

        var statuses = await ReadAsync(server, f.WallId);

        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASession_IsNotCounted_OnItsOwnWall(bool kiosk)
    {
        using var f = await FixtureAsync();
        Bind(f, kiosk, f.WallId);
        await using var server = await ServerAsync(f);

        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, await ReadAsync(server, f.WallId));
    }

    private static async Task<List<HttpStatusCode>> ReadAsync(PublicReadPipeline server, Guid wallId)
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i <= Burst; i++)
        {
            using var response = await server.Client.GetAsync($"/api/walls/{wallId}/docs");
            statuses.Add(response.StatusCode);
        }

        return statuses;
    }

    private static void Bind(DataDocumentFixture f, bool kiosk, Guid wallId)
    {
        f.Kiosk.IsKiosk.Returns(kiosk);
        f.Kiosk.KioskWallId.Returns(kiosk ? wallId : null);
        f.Kiosk.KioskApiKeyId.Returns(f.KioskKeyId);
        f.Kiosk.VisitorWallId.Returns(kiosk ? null : wallId);
        f.Kiosk.VisitorExpiresAt.Returns(kiosk ? null : DateTimeOffset.UtcNow.AddHours(1));
    }

    private static Task<PublicReadPipeline> ServerAsync(DataDocumentFixture f) =>
        PublicReadPipeline.StartAsync(PublicWallsSwitch.On, f.AddServices, app => app.MapWallDocuments());

    // A public wall and a bucket of three that does not refill during the test.
    private static async Task<DataDocumentFixture> FixtureAsync()
    {
        var f = new DataDocumentFixture();
        f.AnonymousLimiter.Dispose();
        f.AnonymousLimiter = new AnonymousReadRateLimiter(Burst, 1, TimeSpan.FromHours(1));
        await f.SeedAsync();
        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == f.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsPublic, true));
        }

        f.Caller = null;
        return f;
    }
}
