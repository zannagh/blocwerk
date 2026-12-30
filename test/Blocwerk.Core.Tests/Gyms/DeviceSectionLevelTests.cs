// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionWriteKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym's own grades over the app's routes, for an app that knows them and for one of today, which does not.</summary>
public sealed class DeviceSectionLevelTests
{
    [Fact]
    public async Task EveryRead_SendsTheLevels_WhileTheyAreOn_AndNoneWhenTheyAreOff()
    {
        using var h = new WallTestHarness();
        var (w, app, levels) = await OnAsync(h);
        var id = Ok<DeviceSectionBoulder>(await app.AddAsync(w, Placed(levels["5"]))).Id;

        var on = await ReadsAsync(h, w, app, id);
        await GradeLevelKit.LevelsAs(h, w.Moderator).SwitchOffAsync(w.GymId);
        var off = await ReadsAsync(h, w, app, id);

        Assert.All(on.Rows(), level => Assert.Equal(("5", false), (level.GetProperty("name").GetString(), level.GetProperty("exact").GetBoolean())));
        Assert.Equal(levels["5"], on.Rows()[0].GetProperty("id").GetGuid());
        Assert.Equal("exact,from,id,name,to", Names(on.Rows()[0]));
        Assert.All(new[] { on.List, on.Page }, a => Assert.Equal(8, a.GetProperty("levels").GetArrayLength()));
        Assert.Equal("countsAs,from,id,name,to", Names(on.List.GetProperty("levels")[0]));
        Assert.All(off.Rows(), level => Assert.Equal(JsonValueKind.Null, level.ValueKind));
        Assert.All(new[] { off.List, off.Page }, a => Assert.Equal(JsonValueKind.Null, a.GetProperty("levels").ValueKind));
    }

    [Fact]
    public async Task AnAppOfToday_AddsByGrade_WhichFindsItsLevel_AndShowsTheSameGrade()
    {
        using var h = new WallTestHarness();
        var (w, app, levels) = await OnAsync(h);

        var added = Ok<DeviceSectionBoulder>(await app.AddAsync(w, Sent("6C")));
        var stored = await GradeLevelKit.BoulderAsync(h, added.Id);

        Assert.Equal("6C", added.Grade);
        Assert.Equal((levels["6"], true), (stored.GradeLevelId!.Value, stored.GradeIsExact));
    }

    [Fact]
    public async Task AnAppOfToday_ChangesARoughBoulder_AndItStaysRough_WithTheGradeSentBackOrLeftOut()
    {
        using var h = new WallTestHarness();
        var (w, app, levels) = await OnAsync(h);
        var added = Ok<DeviceSectionBoulder>(await app.AddAsync(w, Placed(levels["5"])));

        var sentBack = Ok<DeviceSectionBoulder>(await app.Changes.Edit(w.GymId, added.Id, Sent(added.Grade, "blue")));
        var leftOut = Ok<DeviceSectionBoulder>(await app.Changes.Edit(w.GymId, added.Id, Sent(null)));

        Assert.All(new[] { sentBack, leftOut }, b => Assert.Equal((added.Grade, "5", false), (b.Grade, b.Level!.Name, b.Level.IsExact)));
    }

    [Fact]
    public async Task AnAppOfToday_LogsARoughBoulder_AndTheListHasIt()
    {
        using var h = new WallTestHarness();
        var (w, app, levels) = await OnAsync(h);
        var added = Ok<DeviceSectionBoulder>(await app.AddAsync(w, Placed(levels["5"])));

        await new ClimberKit(h, w.Moderator).Attempts.LogAttemptAsync(added.Id, AttemptType.Send);
        var listed = Ok<DeviceSectionBoulders>(await app.Reads.Boulders(w.GymId, w.SectionId)).Boulders.Single(b => b.Id == added.Id);

        Assert.Equal((added.Grade, "Send", false), (listed.Grade, listed.MyBest, listed.Level!.IsExact));
    }

    [Fact]
    public async Task ALevelPicked_IsRough_UntilTheGymSaysHowHard_AndClimbersSayOnlyTheLevel()
    {
        using var h = new WallTestHarness();
        var (w, team, levels) = await OnAsync(h);
        await ClimbersAddAsync(h, w);
        var climber = new DeviceSectionWriteKit(h, await GymKit.AccountAsync(h, "climber"));

        var rough = Ok<DeviceSectionBoulder>(await climber.AddAsync(w, Placed(levels["5"])));
        var hard = Ok<DeviceSectionBoulder>(await team.AddAsync(w, Placed(levels["5"]) with { Grade = "6C" }));
        var moved = Ok<DeviceSectionBoulder>(await team.Changes.Edit(w.GymId, rough.Id, Placed(levels["6"])));
        var refused = await climber.AddAsync(w, Placed(levels["5"]) with { Grade = "6C" });

        Assert.Equal(("5", false), (rough.Level!.Name, rough.Level.IsExact));
        Assert.Equal(("6C", "5", true), (hard.Grade, hard.Level!.Name, hard.Level.IsExact));
        Assert.Equal(("6", false), (moved.Level!.Name, moved.Level.IsExact));
        Assert.Equal(400, Status(refused));
    }

    [Fact]
    public async Task SimilarBoulders_AreFoundByTheLevelAlone()
    {
        using var h = new WallTestHarness();
        var (w, app, levels) = await OnAsync(h);
        var added = Ok<DeviceSectionBoulder>(await app.AddAsync(w, Placed(levels["5"])));

        var found = Ok<List<DeviceSectionBoulder>>(await app.Reads.Similar(w.GymId, w.SectionId, null, "red", levels["5"]));

        Assert.Contains(added.Id, found.Select(b => b.Id));
    }

    [Fact]
    public async Task ALevelSentWhileTheGradesAreOff_IsRefusedWithItsOwnCode_AndNothingIsStored()
    {
        using var h = new WallTestHarness();
        var (w, app, levels) = await OnAsync(h);
        await GradeLevelKit.LevelsAs(h, w.Moderator).SwitchOffAsync(w.GymId);

        var added = await app.AddAsync(w, Placed(levels["5"]));
        var edited = await app.Changes.Edit(w.GymId, w.BoulderId, Placed(levels["5"]));

        Assert.All(new[] { added, edited }, result =>
        {
            Assert.Equal(400, Status(result));
            var error = Assert.IsType<ApiErrorResponse>(Assert.IsAssignableFrom<ObjectResult>(result).Value);
            Assert.Equal((GymGradeLevelService.ChangedMessage, GymAnswers.LevelsChangedCode), (error.Message, error.Code));
        });
        Assert.Null((await GradeLevelKit.BoulderAsync(h, w.BoulderId)).GradeLevelId);
        Assert.Single(Ok<DeviceSectionBoulders>(await app.Reads.Boulders(w.GymId, w.SectionId)).Boulders);
    }

    private static async Task<(SectionWorld W, DeviceSectionWriteKit App, Dictionary<string, Guid> Levels)> OnAsync(WallTestHarness h)
    {
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        var levels = await GradeLevelKit.EightOnAsync(h, w.GymId, w.Moderator);
        return (w, new DeviceSectionWriteKit(h, w.Moderator), levels);
    }

    // A level and no grade, at a place on the map, set yesterday.
    private static DeviceSectionBoulderRequest Placed(Guid level) =>
        Sent(grade: null) with { LevelId = level, SetOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1) };

    private static async Task<LevelReads> ReadsAsync(WallTestHarness h, SectionWorld w, DeviceSectionWriteKit app, Guid id)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(w.Moderator);
        var boulders = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var map = new DeviceGymMapController(app.Gyms, GymMapKit.MapsAs(h, w.Moderator), boulders);
        var day = new DeviceGymDayController(app.Gyms, boulders);
        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
        await boulders.EditAsync(id, new SectionBoulderInput(null, "red", SetOn: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1), Place: new SectionBoulderPlaceChange(new SectionBoulderPlace(2, 2))));
        return new LevelReads(
            id,
            Received(await app.Reads.Boulders(w.GymId, w.SectionId)),
            Received(await new DeviceSectionBoulderKit(h, w.Moderator).GetAsync(w, boulderId: id)),
            Received(await app.Reads.Similar(w.GymId, w.SectionId, "6B", "red")),
            Received(await map.Get(w.GymId, default)),
            Received(await day.Get(w.GymId, today, default)));
    }

    // As the app receives it.
    private static JsonElement Received(IActionResult result) =>
        JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(result).Value, JsonSerializerOptions.Web);

    private static string Names(JsonElement answer) => string.Join(',', answer.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
}
