// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using System.Net;
using System.Text.Json;

namespace Blocwerk.Core.Tests.Public;

/// <summary>The four routes of the gyms for an app without an account, through authentication and the app's authorization.</summary>
public sealed class PublicGymEndpointTests
{
    private const string BoulderNames = "grade,holdColor,holdTypes,id,level,name,place,rule,setOn,styles";

    [Fact]
    public async Task EveryAnswer_HasExactlyTheAgreedNames_AndNothingOfAnybody()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await using var server = await ServerAsync(h);

        var list = await ReadAsync(server, "/api/gyms/visitor");
        var gym = await ReadAsync(server, Gym(w.GymId));
        var section = await ReadAsync(server, Section(w.GymId, w.SectionId));
        var boulder = await ReadAsync(server, Boulder(w.GymId, w.Red));

        Assert.Equal("gyms,nextPage", Names(list));
        Assert.All(list.GetProperty("gyms").EnumerateArray(), g => Assert.Equal("address,id,name", Names(g)));
        Assert.Equal(["Blockhaus", "Zweite"], list.GetProperty("gyms").EnumerateArray().Select(g => g.GetProperty("name").GetString()));
        Assert.Equal("address,id,map,mapBoulders,name,sections", Names(gym));
        var dots = gym.GetProperty("mapBoulders").EnumerateArray().ToList();
        Assert.Equal(new[] { w.Red, w.Outside }.Order(), dots.Select(b => b.GetProperty("id").GetGuid()).Order());
        Assert.All(dots, b => Assert.Equal("grade,holdColor,id,level,name,place,sectionId,setOn", Names(b)));
        var card = Assert.Single(gym.GetProperty("sections").EnumerateArray());
        Assert.Equal("boulderCount,holdColors,id,lastSet,name,nextReset", Names(card));
        Assert.Equal(2, card.GetProperty("boulderCount").GetInt32());
        Assert.Equal("2026-12-20", card.GetProperty("lastSet").GetString());
        Assert.Equal(["blue", "red"], card.GetProperty("holdColors").EnumerateArray().Select(c => c.GetString()).Order());
        var map = gym.GetProperty("map");
        Assert.Equal("floors", Names(map));
        var floor = Assert.Single(map.GetProperty("floors").EnumerateArray());
        Assert.Equal("height,id,labels,name,outline,sections,walls,width", Names(floor));
        Assert.Equal("id,name,points", Names(Assert.Single(floor.GetProperty("sections").EnumerateArray())));
        Assert.Equal("boulders,gymId,id,name,nextReset", Names(section));
        var standing = section.GetProperty("boulders").EnumerateArray().ToList();
        Assert.Equal([w.Red, w.Outside], standing.Select(b => b.GetProperty("id").GetGuid()));
        Assert.All(standing, b => Assert.Equal(BoulderNames, Names(b)));
        Assert.Equal(19, standing[1].GetProperty("place").GetProperty("x").GetDouble());
        Assert.Equal("boulder,gymId,nextReset,sectionId,sectionName", Names(boulder));
        Assert.Equal(BoulderNames, Names(boulder.GetProperty("boulder")));
        foreach (var answer in new[] { list, gym, section, boulder })
        {
            w.AssertNothingUnseen(answer.GetRawText());
        }
    }

    [Fact]
    public async Task TheBouldersLevels_AreSent_WhileTheGymsGradesAreOn()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await GradeLevelKit.GradeAsync(h, w.Red, "6A");
        await GradeLevelKit.EightOnAsync(h, w.GymId, w.Climber);
        await using var server = await ServerAsync(h);

        var gym = await ReadAsync(server, Gym(w.GymId));
        var section = await ReadAsync(server, Section(w.GymId, w.SectionId));
        var boulder = await ReadAsync(server, Boulder(w.GymId, w.Red));

        JsonElement[] red =
        [
            gym.GetProperty("mapBoulders").EnumerateArray().Single(b => b.GetProperty("id").GetGuid() == w.Red),
            section.GetProperty("boulders").EnumerateArray().Single(b => b.GetProperty("id").GetGuid() == w.Red),
            boulder.GetProperty("boulder"),
        ];
        Assert.All(red, b => Assert.Equal("exact,from,id,name,to", Names(b.GetProperty("level"))));
        Assert.All(red, b => Assert.Equal("6A", b.GetProperty("grade").GetString()));
    }

    [Fact]
    public async Task OnlyTheGymsStylesAndHoldTypes_AreSent_AsNames_NeverAVote()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await w.NameAndVoteAsync(h);
        await using var server = await ServerAsync(h);

        var answer = await ReadAsync(server, Boulder(w.GymId, w.Red));
        var boulder = answer.GetProperty("boulder");

        Assert.Equal(["Dynamic"], boulder.GetProperty("styles").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal(["Heel hook"], boulder.GetProperty("holdTypes").EnumerateArray().Select(s => s.GetString()));
        Assert.DoesNotContain("Power", answer.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Crimp", answer.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WhatIsNotToBeSeen_IsThe404OfNothing_AndNeverStored()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await using var server = await ServerAsync(h);
        string[] paths =
        [
            Gym(w.Hidden.Gym), Gym(Guid.NewGuid()), Section(w.Hidden.Gym, w.Hidden.Section), Boulder(w.Hidden.Gym, w.Hidden.Boulder),
            Section(w.GymId, w.ShutSectionId), Section(w.GymId, w.Other.Section), Section(w.Other.Gym, w.SectionId),
            Boulder(w.GymId, w.Gone.Draft), Boulder(w.GymId, w.Gone.Archived), Boulder(w.GymId, w.Gone.Taken), Boulder(w.GymId, w.Gone.Reported), Boulder(w.GymId, w.Gone.Shut),
            Boulder(w.GymId, w.Other.Boulder), Boulder(w.Other.Gym, w.Red),
        ];

        foreach (var path in paths)
        {
            await AssertRefusedAsync(server, new HttpRequestMessage(HttpMethod.Get, path));
        }
    }

    /// <summary>
    /// Outside the API prefixes a key makes no principal (<c>ApiKeySurface</c>): there is only its header. A linked device's
    /// principal is refused too, should the surface ever grow.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("device")]
    public async Task AKey_IsRefusedOnEveryRoute(string? principal)
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await using var server = await ServerAsync(h);

        foreach (var path in Routes(w))
        {
            var request = principal is null ? new HttpRequestMessage(HttpMethod.Get, path) : PublicReadPipeline.As(principal, path);
            if (principal is null)
            {
                request.Headers.Add("Authorization", "Bearer bwk_something");
            }

            await AssertRefusedAsync(server, request);
        }
    }

    [Fact]
    public async Task WithTheSwitchOff_EveryRouteIs404()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await using var server = await ServerAsync(h, PublicWallsSwitch.Off);

        foreach (var path in Routes(w))
        {
            await AssertRefusedAsync(server, new HttpRequestMessage(HttpMethod.Get, path));
        }
    }

    [Fact]
    public async Task ReadsAreCountedPerAddress_AndARefusalIsNeverStored()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await using var server = await ServerAsync(h, burst: 1);
        using var first = await server.Client.GetAsync(Gym(w.GymId));
        using var second = await server.Client.GetAsync(Section(w.GymId, w.SectionId));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("no-store", first.Headers.CacheControl?.ToString());
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal("no-store", second.Headers.CacheControl?.ToString());
        Assert.NotNull(second.Headers.RetryAfter);
    }

    [Theory]
    [InlineData("/api/gyms/visitor", true)]
    [InlineData("/api/gyms/a/visitor", true)]
    [InlineData("/api/gyms/a/sections/b/visitor/", true)]
    [InlineData("/api/gyms/a/boulders/b/visitor", true)]
    [InlineData("/api/gyms/a/map/pictures/b", false)]
    [InlineData("/api/gyms/a/map/pictures/visitor", false)]
    [InlineData("/api/gyms/a/other/b/visitor", false)]
    public void OnlyTheFourRoutes_AreAnonymousReads(string path, bool read)
    {
        Assert.Equal(read, AnonymousReadRoutes.IsRead("GET", path));
        Assert.False(AnonymousReadRoutes.IsRead("POST", path));
    }

    private static string Gym(Guid gym) => $"/api/gyms/{gym}/visitor";

    private static string Section(Guid gym, Guid section) => $"/api/gyms/{gym}/sections/{section}/visitor";

    private static string Boulder(Guid gym, Guid boulder) => $"/api/gyms/{gym}/boulders/{boulder}/visitor";

    private static string[] Routes(PublicGymWorld w) =>
        ["/api/gyms/visitor", Gym(w.GymId), Section(w.GymId, w.SectionId), Boulder(w.GymId, w.Red)];

    private static string Names(JsonElement answer) => string.Join(',', answer.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));

    private static async Task<JsonElement> ReadAsync(PublicReadPipeline server, string path) =>
        JsonDocument.Parse(await server.Client.GetStringAsync(path)).RootElement;

    private static async Task AssertRefusedAsync(PublicReadPipeline server, HttpRequestMessage request)
    {
        using (request)
        using (var response = await server.Client.SendAsync(request))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
            Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
        }
    }

    private static Task<PublicReadPipeline> ServerAsync(WallTestHarness h, PublicWallsSwitch? publicWalls = null, int burst = 100) =>
        PublicReadPipeline.StartAsync(
            publicWalls ?? PublicWallsSwitch.On,
            services =>
            {
                services.AddSingleton(new PublicGymReader(new PublicOnlyDbContextFactory(h.RootContextFactory, publicWalls ?? PublicWallsSwitch.On)));
                services.AddSingleton(new PublicPageBucket(burst, TimeSpan.FromHours(1)));
                services.AddSingleton(Substitute.For<IKioskContext>());
                services.AddSingleton(VisitorContentWorld.Nobody());
            },
            app => app.MapPublicGyms(publicWalls ?? PublicWallsSwitch.On));
}
