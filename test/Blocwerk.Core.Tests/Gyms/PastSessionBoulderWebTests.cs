// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Sessions;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The routes' answers for the boulders of a past session, and the picker's markup.</summary>
public sealed class PastSessionBoulderWebTests
{
    [Fact]
    public async Task TheRoute_AnswersEachRefusal()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var api = new MePastSessionsController(kit.Sessions, Substitute.For<IProgressionService>());
        var id = kit.World.BoulderId;
        Task<IActionResult> Send(Guid? gymId, params PastSessionBoulderRequest?[] boulders) => api.AddPast(new PastSessionRequest
        {
            GymId = gymId, StartedAt = "2026-03-09T18:00:00+01:00", Minutes = 60, Boulders = [.. boulders],
        });
        PastSessionBoulderRequest Pick(string? type) => new() { BoulderId = id, Type = type };

        Refused(await Send(kit.World.GymId, new PastSessionBoulderRequest { Type = "Send" }), 400, PastSessionRequest.BoulderIdMessage);
        Refused(await Send(kit.World.GymId, [null]), 400, PastSessionRequest.BoulderIdMessage);
        Refused(await Send(kit.World.GymId, Pick("1")), 400, GymAnswers.TypeMessage);
        Refused(await Send(kit.World.GymId, Pick("Send"), Pick("Send")), 400, SessionService.BoulderTwiceMessage);
        Refused(await Send(Guid.NewGuid(), Pick("Send")), 404, GymService.NotFoundMessage);
        Assert.IsType<OkObjectResult>(await Send(kit.World.GymId, Pick("flash")));
        Assert.Equal(AttemptType.Flash, Assert.Single(await kit.LogsAsync()).Type);

        await using (var db = kit.Harness.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = kit.World.GymId, UserId = kit.Climber.Id, BarredById = kit.World.Owner.Id });
            await db.SaveChangesAsync();
        }

        Refused(await Send(kit.World.GymId, Pick("Send")), 403, GymClimberAccess.NotNow);
    }

    [Fact]
    public async Task TheDayRoute_AnswersTheSections_AndRefusesADayOrGymThatIsNone()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var api = new DeviceGymDayController(GymKit.ServiceAs(kit.Harness, kit.Climber), SectionBoulderServiceTests.BouldersAs(kit.Harness, kit.Climber));

        var day = Assert.IsType<GymDay>(Assert.IsType<OkObjectResult>(await api.Get(kit.World.GymId, "2026-03-09", default)).Value);

        Assert.Equal(("Cave", kit.World.BoulderId), (day.Sections[0].Name, day.Sections[0].Boulders[0].Id));
        foreach (var none in new[] { "9.3.2026", "2026-3-9", string.Empty, null })
        {
            Refused(await api.Get(kit.World.GymId, none, default), 400, DeviceGymDayController.DayMessage);
        }

        Refused(await api.Get(Guid.NewGuid(), "2026-03-09", default), 404, GymService.NotFoundMessage);
    }

    [Fact]
    public async Task ThePicker_ListsTheSectionsOfTheDay_OrSaysThatNoneAreKnown()
    {
        var boulder = new GymDayBoulder(Guid.NewGuid(), "Red", "6A", "red", null, null, false);
        var picks = new PastPicks();
        picks.Set(boulder, AttemptType.Send);

        var html = await RenderAsync(picks, new GymDaySection(Guid.NewGuid(), "Cave", [boulder]));
        var none = await RenderAsync(picks);

        Assert.Contains(">Cave</span>", html);
        Assert.Contains("1 picked", html);
        Assert.Contains("1 boulder picked", html);
        Assert.Contains("No boulders are known for that day.", none);
        Assert.Equal(0, picks.Count);
    }

    private static async Task<string> RenderAsync(PastPicks picks, params GymDaySection[] sections)
    {
        var boulders = Substitute.For<ISectionBoulderService>();
        boulders.OnDayAsync(Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(new GymDay(PastBoulderKit.Day, sections));
        await using var services = new ServiceCollection().AddLogging()
            .AddSingleton(boulders).AddSingleton(Substitute.For<IGymMapService>())
            .BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);
        return await renderer.RenderAsync<PastBoulderPicker>(new Dictionary<string, object?>
        {
            [nameof(PastBoulderPicker.GymId)] = Guid.NewGuid(),
            [nameof(PastBoulderPicker.Day)] = PastBoulderKit.Day,
            [nameof(PastBoulderPicker.Picks)] = picks,
        });
    }

    private static void Refused(IActionResult result, int status, string message)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal((status, message), (refused.StatusCode, Assert.IsType<ApiErrorResponse>(refused.Value).Message));
    }
}
