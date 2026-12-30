// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary><c>/api/v1/gyms/{g}/map</c> for the companion app.</summary>
public sealed class DeviceGymMapControllerTests
{
    [Fact]
    public async Task TheMap_HasItsOpenSectionsAndWhatStandsThere_UnderTheAgreedNames()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");

        await using (var db = h.CreateContext())
        {
            db.Attempts.Add(new Attempt { BoulderId = w.Red, UserId = climber.Id, Type = AttemptType.Flash });
            (await db.Boulders.IgnoreQueryFilters().SingleAsync(b => b.Id == w.Red)).Styles = BoulderStyle.Power;
            await db.SaveChangesAsync();
        }

        var answer = await ReadAsync(h, climber, w.GymId);

        Assert.Equal("boulders,map", Names(answer));
        Assert.Equal("floors", Names(answer.GetProperty("map")));
        var floor = Assert.Single(answer.GetProperty("map").GetProperty("floors").EnumerateArray());
        Assert.Equal(w.SectionId, Assert.Single(floor.GetProperty("sections").EnumerateArray()).GetProperty("id").GetGuid());
        var boulders = answer.GetProperty("boulders").EnumerateArray().ToList();

        // A reported one too: somebody signed in sees it until the gym decides.
        Assert.Equal([w.Gone.Reported, w.Red, w.Outside], boulders.Select(b => b.GetProperty("id").GetGuid()));
        Assert.All(boulders, b => Assert.Equal("grade,holdColor,id,level,myBest,name,place,sectionId,setOn,tags", Names(b)));
        Assert.Equal([null, "Flash", null], boulders.Select(b => b.GetProperty("myBest").GetString()));
        Assert.Equal(["Power"], boulders[1].GetProperty("tags").GetProperty("styles").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal(19, boulders[2].GetProperty("place").GetProperty("x").GetDouble());
    }

    [Fact]
    public async Task WithoutAPublishedMap_ThereAreNoBoulders_AndAHiddenGymIsNotFound()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");

        var none = await ReadAsync(h, climber, w.Other.Gym);
        var hidden = await As(h, climber).Get(w.Hidden.Gym, default);

        Assert.Equal(JsonValueKind.Null, none.GetProperty("map").ValueKind);
        Assert.Empty(none.GetProperty("boulders").EnumerateArray());
        Assert.Equal(404, Assert.IsType<ObjectResult>(hidden).StatusCode);
    }

    private static DeviceGymMapController As(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new DeviceGymMapController(GymKit.ServiceAs(h, who), GymMapKit.MapsAs(h, who), SectionBoulderServiceTests.BouldersAs(h, who));
    }

    private static async Task<JsonElement> ReadAsync(WallTestHarness h, User who, Guid gymId)
    {
        var result = Assert.IsType<OkObjectResult>(await As(h, who).Get(gymId, default));
        return JsonSerializer.SerializeToElement(result.Value, JsonSerializerOptions.Web);
    }

    private static string Names(JsonElement answer) => string.Join(',', answer.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
}
