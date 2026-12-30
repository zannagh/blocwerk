// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Core.Tests.ApiAnswers;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionWriteKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A boulder's place on the gym's map from the app: set, moved, left alone and taken away.</summary>
public sealed class DeviceBoulderPlaceTests
{
    [Fact]
    public async Task APlace_IsSet_LeftByAChangeWithoutOne_Moved_AndTakenAway()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        var team = new DeviceSectionWriteKit(h, w.Moderator);

        var added = Ok<DeviceSectionBoulder>(await team.AddAsync(w, Sent() with { Place = new(2, 3) }));
        var left = Ok<DeviceSectionBoulder>(await team.Changes.Edit(w.GymId, added.Id, Sent(null)));
        var moved = Ok<DeviceSectionBoulder>(await team.Changes.Edit(w.GymId, added.Id, Sent(null) with { Place = new(4, 1.5), ClearPlace = true }));
        var page = Ok<DeviceSectionBoulderPage>(await new DeviceSectionBoulderKit(h, w.Moderator).GetAsync(w, boulderId: added.Id));
        var cleared = Ok<DeviceSectionBoulder>(await team.Changes.Edit(w.GymId, added.Id, Sent(null) with { ClearPlace = true }));

        Assert.Equal(new SectionBoulderPlace(2, 3), added.Place);
        Assert.Equal(new SectionBoulderPlace(2, 3), left.Place);
        Assert.Equal(new SectionBoulderPlace(4, 1.5), moved.Place);
        Assert.Equal(new SectionBoulderPlace(4, 1.5), page.Place);
        Assert.Null(cleared.Place);
    }

    [Fact]
    public async Task APlaceOutsideTheSection_IsA400_AndAClimberPlacesOnlyTheirOwn()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        await ClimbersAddAsync(h, w);
        var climber = new DeviceSectionWriteKit(h, await GymKit.AccountAsync(h, "climber"));

        Refused(400, SectionBoulderService.PlaceMessage, await climber.AddAsync(w, Sent() with { Place = new(8, 8) }));
        Refused(403, SectionBoulderService.NotAllowed, await climber.Changes.Edit(w.GymId, w.BoulderId, Sent(null) with { Place = new(2, 3) }));
        var own = Ok<DeviceSectionBoulder>(await climber.AddAsync(w, Sent() with { Place = new(2, 3) }));

        Assert.Equal(new SectionBoulderPlace(2, 3), own.Place);
    }

    [Fact]
    public async Task OverHttp_ABoulderIsAddedAndChanged_AsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        await using var host = await HostAsync(h, w);

        await host.AnswersAsDescribedAsync(
            "POST", $"/api/v1/gyms/{w.GymId}/sections/{w.SectionId}/boulders", """{"grade":"6A","holdColor":"red","place":{"x":2,"y":3}}""");
        await host.AnswersAsDescribedAsync(
            "PUT", $"/api/v1/gyms/{w.GymId}/boulders/{w.BoulderId}", """{"holdColor":"red","place":{"x":4,"y":1.5}}""");
        await host.AnswersAsDescribedAsync("GET", $"/api/v1/gyms/{w.GymId}/sections/{w.SectionId}/boulders");

        var places = (await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).ListAsync(w.SectionId))!.Boulders.Select(b => b.Place);
        Assert.Equal([new SectionBoulderPlace(2, 3), new SectionBoulderPlace(4, 1.5)], places.OrderBy(p => p!.X));
    }

    // Read as 0, a coordinate left out would move the boulder without a word.
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"x":2}""")]
    [InlineData("""{"y":3}""")]
    [InlineData("""{"x":2,"y":null}""")]
    public async Task OverHttp_APlaceWithoutBothCoordinates_IsA400_AndChangesNothing(string place)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        await using var host = await HostAsync(h, w);
        var (section, boulder) = ($"/api/v1/gyms/{w.GymId}/sections/{w.SectionId}/boulders", $"/api/v1/gyms/{w.GymId}/boulders/{w.BoulderId}");
        await host.AnswersAsDescribedAsync("PUT", boulder, """{"holdColor":"red","place":{"x":4,"y":1.5}}""");
        var body = $$"""{"grade":"6A","holdColor":"red","place":{{place}}}""";

        Assert.Equal(400, await host.StatusAsync("PUT", boulder, body));
        Assert.Equal(400, await host.StatusAsync("POST", section, body));

        var only = Assert.Single((await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).ListAsync(w.SectionId))!.Boulders);
        Assert.Equal(new SectionBoulderPlace(4, 1.5), only.Place);
    }

    private static Task<AnswerHost> HostAsync(WallTestHarness h, SectionWorld w) => AnswerHost.StartAsync(h, services => services
        .AddSingleton<ISectionBoulderService>(SectionBoulderServiceTests.BouldersAs(h, w.Moderator))
        .AddSingleton(new DeviceWriteReceiptService(h.DbContextFactory)));

    private static void Refused(int status, string message, IActionResult result) =>
        Assert.Equal((status, message), (Status(result), Assert.IsType<ApiErrorResponse>(((ObjectResult)result).Value).Message));
}
