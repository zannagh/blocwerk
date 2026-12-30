// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Votes in a gym's levels over the app's routes, for an app that knows them and for one of contract 1.3.0.</summary>
public sealed class DeviceSectionLevelVoteTests
{
    [Fact]
    public async Task ALevelIsVotedWithoutAGrade_AndTheAnswerHasIt()
    {
        using var h = new WallTestHarness();
        var (w, _, levels) = await LevelVoteKit.OnAsync(h);
        var app = new DeviceSectionBoulderKit(h, await LevelVoteKit.ClimberAsync(h, w.BoulderId, "climber"));

        var answer = await app.Votes.Put(w.GymId, w.BoulderId, new DeviceGradeVoteRequest(null, "6B", LevelId: levels["6"]));

        var block = Assert.Single(Ok<DeviceGradeVotes>(answer).Laps);
        Assert.Equal(("6C", true), (block.Mine!.Grade, block.Disputed));
        var sent = JsonSerializer.SerializeToElement(block, JsonSerializerOptions.Web).GetProperty("levels");
        Assert.Equal("above,below,mine,set,votes", string.Join(',', sent.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
        Assert.Equal((levels["6"], "6"), (sent.GetProperty("mine").GetProperty("id").GetGuid(), sent.GetProperty("mine").GetProperty("name").GetString()));
        Assert.Equal(1, Assert.Single(sent.GetProperty("votes").EnumerateArray()).GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task AnAppOfToday_VotesByGrade_AndTheVoteStandsWithTheLevelThatFits()
    {
        using var h = new WallTestHarness();
        var (w, _, _) = await LevelVoteKit.OnAsync(h);
        var app = new DeviceSectionBoulderKit(h, await LevelVoteKit.ClimberAsync(h, w.BoulderId, "climber"));

        var other = Assert.Single(Ok<DeviceGradeVotes>(await app.Votes.Put(w.GymId, w.BoulderId, new DeviceGradeVoteRequest("6C", "6B"))).Laps);
        var stored = Assert.Single(await LevelVoteKit.VotesAsync(h, w.BoulderId));
        var right = Assert.Single(Ok<DeviceGradeVotes>(await app.Votes.Put(w.GymId, w.BoulderId, new DeviceGradeVoteRequest("6B", "6B"))).Laps);

        Assert.Equal("6C", stored.Grade);
        Assert.Null(stored.LevelId);
        Assert.Null(other.Levels!.Mine);
        Assert.Equal(("6C", "6"), (other.Mine!.Grade, Assert.Single(other.Levels.Votes).Name));
        Assert.Equal((false, "5"), (right.Disputed, Assert.Single(right.Levels!.Votes).Name));
        Assert.Equal(400, Status(await app.Votes.Put(w.GymId, w.BoulderId, new DeviceGradeVoteRequest(null, "6B"))));
    }

    [Fact]
    public async Task ALevelTheGymNoLongerHas_OrAnyWhileItsGradesAreOff_IsRefusedWithItsOwnCode()
    {
        using var h = new WallTestHarness();
        var (w, table, levels) = await LevelVoteKit.OnAsync(h);
        var app = new DeviceSectionBoulderKit(h, await LevelVoteKit.ClimberAsync(h, w.BoulderId, "climber"));

        var unknown = await app.Votes.Put(w.GymId, w.BoulderId, new DeviceGradeVoteRequest(null, "6B", LevelId: Guid.NewGuid()));
        await table.SwitchOffAsync(w.GymId);
        var off = await app.Votes.Put(w.GymId, w.BoulderId, new DeviceGradeVoteRequest("6C", "6B", LevelId: levels["6"]));

        Assert.All(new[] { unknown, off }, result =>
        {
            Assert.Equal(400, Status(result));
            var error = Assert.IsType<ApiErrorResponse>(Assert.IsAssignableFrom<ObjectResult>(result).Value);
            Assert.Equal((GymGradeLevelService.ChangedMessage, GymAnswers.LevelsChangedCode), (error.Message, error.Code));
        });
        Assert.Empty(await LevelVoteKit.VotesAsync(h, w.BoulderId));
    }
}
