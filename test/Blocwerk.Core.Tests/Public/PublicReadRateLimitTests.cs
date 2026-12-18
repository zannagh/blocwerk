// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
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

        var statuses = await ReadAsync(server, f.WallId, who: null);

        Assert.Equal(Limited, statuses);
    }

    [Fact]
    public async Task ASignedInStranger_HitsTheSameLimit_OnAPublicWall()
    {
        var stranger = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        using var f = await FixtureAsync(stranger);
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        Assert.Equal(Limited, await ReadAsync(server, f.WallId, stranger.Id.ToString()));
    }

    [Fact]
    public async Task AMemberOfAnotherWall_ReadingAPublicWall_IsCountedAsAStranger()
    {
        using var f = await FixtureAsync(caller: null);
        var elsewhere = new User { Identifier = "elsewhere@test", DisplayName = "Elsewhere" };
        await using (var db = f.Harness.CreateContext())
        {
            var theirs = new Wall { Name = "Theirs", OwnerId = elsewhere.Id };
            db.Users.Add(elsewhere);
            db.Walls.Add(theirs);
            db.WallMembers.Add(new WallMember { WallId = theirs.Id, UserId = elsewhere.Id, Role = WallRole.Admin });
            await db.SaveChangesAsync();
        }

        f.Caller = elsewhere;
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        Assert.Equal(Limited, await ReadAsync(server, f.WallId, elsewhere.Id.ToString()));
    }

    [Theory]
    [InlineData(WallRole.Admin)]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberOfThePublicWall_WhateverTheirRole_IsNeverCounted(WallRole role)
    {
        using var f = await FixtureAsync(caller: null);
        var member = await f.Harness.AddMemberAsync("one-of-us@test", role);
        f.Caller = member;
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        Assert.All(await ReadAsync(server, f.WallId, member.Id.ToString()), s => Assert.Equal(HttpStatusCode.OK, s));
    }

    [Fact]
    public async Task AMembersDeviceKey_IsNeverCounted()
    {
        using var f = await FixtureAsync(caller: null);

        // The test device key carries its owner's sign-in name and subject, as a real one does; no user id claim.
        f.Caller = await f.Harness.AddMemberAsync("Some Climber__gh|4711", WallRole.Member);
        f.DeviceKeys.IsLiveAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        Assert.All(await ReadAsync(server, f.WallId, "device"), s => Assert.Equal(HttpStatusCode.OK, s));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASignedInReader_OfAShareLinkOrTheDemo_OnAWallThatIsNotPublic_IsNotCounted_AsWithTheSwitchOff(bool demo)
    {
        var stranger = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        using var f = await FixtureAsync(stranger);
        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == f.WallId)
                .ExecuteUpdateAsync(u => u.SetProperty(w => w.IsPublic, false).SetProperty(w => w.IsDemo, demo));
        }

        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        var statuses = await ReadAsync(server, f.WallId, stranger.Id.ToString(), "?token=" + DataDocumentFixture.ShareToken);

        Assert.All(statuses, s => Assert.Equal(HttpStatusCode.OK, s));
    }

    [Fact]
    public async Task ASignedInStranger_WithAShareToken_OnAPublicWall_IsCounted_AsACallerWithNothingAndAShareTokenIs()
    {
        var stranger = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        using var f = await FixtureAsync(stranger);
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        Assert.Equal(Limited, await ReadAsync(server, f.WallId, stranger.Id.ToString(), "?token=" + DataDocumentFixture.ShareToken));
    }

    [Fact]
    public async Task WithTheSwitchOff_ASignedInCaller_IsNotCounted_AsBefore()
    {
        var stranger = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        using var f = await FixtureAsync(stranger);
        f.PublicWalls = PublicWallsSwitch.Off;
        await using var server = await ServerAsync(f, PublicWallsSwitch.Off);

        // Not a member and no public walls: every read is the unknown wall's 404, and none is a 429.
        Assert.All(await ReadAsync(server, f.WallId, stranger.Id.ToString()), s => Assert.Equal(HttpStatusCode.NotFound, s));
    }

    [Fact]
    public async Task BehindABusyAddress_WithItsBucketEmpty_AMemberStillReadsTheirPublicAndTheirPrivateWall()
    {
        using var f = await FixtureAsync(caller: null);
        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        // Visitors on the same address (gym wifi) empty its bucket.
        Assert.Equal(Limited, await ReadAsync(server, f.WallId, who: null));

        // The owner of both walls, never seen by the limiter before: nothing is remembered and nothing may be looked up.
        f.Caller = f.Harness.Owner;
        var owner = f.Harness.Owner.Id.ToString();
        var publicWall = await ReadAsync(server, f.WallId, owner);
        var privateWall = await ReadAsync(server, f.OtherWallId, owner);

        Assert.All(publicWall, s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.All(privateWall, s => Assert.Equal(HttpStatusCode.OK, s));
    }

    [Fact]
    public async Task AnErasedOrSuspendedMembersCookie_IsNotAMembers_ItIsCountedOnAPublicWall()
    {
        using var f = await FixtureAsync(caller: null);
        var gone = await f.Harness.AddMemberAsync("gone@test", WallRole.Member);
        await using (var db = f.Harness.CreateContext())
        {
            await db.Users.IgnoreQueryFilters().Where(u => u.Id == gone.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.SuspendedAt, DateTimeOffset.UtcNow));
        }

        await using var server = await ServerAsync(f, PublicWallsSwitch.On);

        // Whatever the gate answers an account that may not sign in, the limiter counts it as it counts nobody.
        var statuses = await ReadAsync(server, f.WallId, gone.Id.ToString());

        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, statuses.Take(Burst));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }

    [Fact]
    public void AFloodOfOneKindOfAnswer_ForgetsOnlyItsOwnKind()
    {
        var yes = new ExpiringAnswers<int, bool>(4, TimeSpan.FromMinutes(1));
        var no = new ExpiringAnswers<int, bool>(4, TimeSpan.FromMinutes(1));
        yes.Set(1, true);
        for (var i = 0; i < 100; i++)
        {
            no.Set(i, true);
        }

        Assert.True(yes.TryGet(1, out _));
        Assert.True(no.Count <= 4);
        Assert.False(new ExpiringAnswers<int, bool>(4, TimeSpan.Zero).TryGet(1, out _));
    }

    private static HttpStatusCode[] Limited => Enumerable.Repeat(HttpStatusCode.OK, Burst).Append(HttpStatusCode.TooManyRequests).ToArray();

    private static async Task<List<HttpStatusCode>> ReadAsync(PublicReadPipeline server, Guid wallId, string? who, string query = "")
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i <= Burst; i++)
        {
            var path = $"/api/walls/{wallId}/docs{query}";
            using var response = who is null ? await server.Client.GetAsync(path) : await server.Client.SendAsync(PublicReadPipeline.As(who, path));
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
