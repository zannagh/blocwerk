// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.Gyms.StyleKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Styles and hold types on the companion app's routes.</summary>
public sealed class DeviceSectionStyleTests
{
    [Fact]
    public async Task Put_SetsTheCallersVoteByName_AndRefusesAnUnknownOne()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await LogAsync(h, w.BoulderId, climber);
        var routes = new DeviceGymStylesController(SectionBoulderServiceTests.BouldersAs(h, climber), StylesAs(h, climber));

        var answer = DeviceSectionBoulderKit.Ok<DeviceStyleVoteResponse>(
            await routes.Put(w.GymId, w.BoulderId, new DeviceStyleChoice(["Power"], ["Heel hook"])));

        Assert.Equal(["Power"], answer.Mine!.Styles);
        Assert.Equal(("Power", 1), (answer.Tags!.VotedStyles[0].Name, answer.Tags.VotedStyles[0].Count));
        Assert.Equal("Heel hook", Assert.Single(answer.Tags.VotedHoldTypes).Name);
        Assert.Equal(400, DeviceSectionBoulderKit.Status(await routes.Put(w.GymId, w.BoulderId, new DeviceStyleChoice(["Juggy"], null))));
        Assert.Equal(404, DeviceSectionBoulderKit.Status(await routes.Put(Guid.NewGuid(), w.BoulderId, new DeviceStyleChoice(["Power"], null))));
    }

    [Theory]
    [InlineData("hidden gym")]
    [InlineData("taken down")]
    [InlineData("barred")]
    public async Task EmptyLists_TakeTheVoteBack_AlsoWhereTheCallerNoLongerReadsTheBoulder(string when)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await VoterAsync(h, w, "climber", BoulderStyle.Power);
        await using (var db = h.CreateContext())
        {
            db.BoulderComments.Add(new BoulderComment { BoulderId = w.BoulderId, UserId = climber.Id, Text = "Nice" });
            await db.SaveChangesAsync();
            await db.Gyms.IgnoreQueryFilters().Where(_ => when == "hidden gym").ExecuteUpdateAsync(s => s.SetProperty(g => g.IsHidden, true));
            await db.Boulders.IgnoreQueryFilters().Where(_ => when == "taken down")
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.TakenDown, BoulderTakeDown.ByGym));
        }

        if (when == "barred")
        {
            await GymBarTests.BarAsync(h, w, climber);
        }

        var routes = new DeviceGymStylesController(SectionBoulderServiceTests.BouldersAs(h, climber), StylesAs(h, climber));
        var refused = DeviceSectionBoulderKit.Status(await routes.Put(w.GymId, w.BoulderId, new DeviceStyleChoice(["Dynamic"], null)));
        Assert.Equal(when == "barred" ? 403 : 404, refused);
        Assert.Single(await RowsAsync(h));

        var done = DeviceSectionBoulderKit.Ok<DeviceStyleVoteResponse>(await routes.Put(w.GymId, w.BoulderId, new DeviceStyleChoice([], [])));

        Assert.Empty(await RowsAsync(h));
        Assert.Null(done.Mine);
        Assert.Equal(when == "barred", done.Tags is not null);

        // One that is not there is answered as one that is hidden from the caller.
        Assert.Equal(new DeviceStyleVoteResponse(null, null), DeviceSectionBoulderKit.Ok<DeviceStyleVoteResponse>(
            await routes.Put(w.GymId, Guid.NewGuid(), new DeviceStyleChoice([], []))));
    }

    [Fact]
    public void TheForm_SendsTheGymsWordByName_AndNothingWhenLeftOut()
    {
        var named = new DeviceSectionBoulderRequest(null, "6A", "red", null, null, null, ["Power"], []).ToInput();
        var older = new DeviceSectionBoulderRequest(null, "6A", "red", null, null, null).ToInput();

        Assert.Equal((BoulderStyle.Power, BoulderHoldType.None), (named.Styles, named.HoldTypes));
        Assert.Null(older.Styles);
        Assert.Null(older.HoldTypes);
    }
}
