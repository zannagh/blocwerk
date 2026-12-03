// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests;

/// <summary>Workout times from Apple Health on an activity: opt-in, precedence, Undo, repeats and limits.</summary>
public sealed class HealthTimeTests
{
    private static readonly DateTimeOffset Start = SessionHistoryWorld.Evening - TimeSpan.FromMinutes(10);
    private static readonly DateTimeOffset End = SessionHistoryWorld.Evening + TimeSpan.FromMinutes(100);

    [Fact]
    public async Task WithoutOptIn_NothingIsStored()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();

        Assert.Equal("notEnabled", HealthWorld.Reason(await w.SendAsync(id, Start, End, effort: 5)));
        var activity = await w.ActivityAsync(id);
        Assert.Null(activity.HealthStart);
        Assert.Null(activity.Effort);
    }

    [Fact]
    public async Task AWorkout_AdjustsTheLength_AndUndoGivesTheSessionBack()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        w.After(TimeSpan.FromHours(1));
        var id = (await w.Sessions.FinishSessionAsync(session.Id))!.ActivityId!.Value;
        w.After(TimeSpan.FromHours(1));
        await w.Health().SetOptInAsync(true);

        Assert.IsType<NoContentResult>(await w.SendAsync(id, Start, End));
        var adjusted = await w.DetailAsync(id);
        Assert.Equal((110, ActivityTimeSource.Health), (adjusted.DurationMinutes, adjusted.TimeSource));

        Assert.IsType<NoContentResult>(await w.Phone().ClearTime(id));
        Assert.IsType<NoContentResult>(await w.Phone().ClearTime(id));
        var undone = await w.DetailAsync(id);
        Assert.Equal((60, ActivityTimeSource.LiveSession), (undone.DurationMinutes, undone.TimeSource));
    }

    [Fact]
    public async Task ASecondSendOfTheSame_ChangesNothing_EvenWithTheOldRevision()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        var request = new HealthTimeRequest { Revision = (await w.ActivityAsync(id)).Revision, Start = Start, End = End, Effort = 6 };

        Assert.IsType<NoContentResult>(await w.Phone().SetTime(id, request));
        var revision = (await w.ActivityAsync(id)).Revision;
        Assert.IsType<NoContentResult>(await w.Phone().SetTime(id, request));

        Assert.Equal(revision, (await w.ActivityAsync(id)).Revision);
    }

    [Fact]
    public async Task AChangedActivity_RefusesAnOldMatch()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        var old = (await w.ActivityAsync(id)).Revision;
        await w.LogAsync(w.Clock.GetUtcNow());

        var result = await w.Phone().SetTime(id, new HealthTimeRequest { Revision = old, Start = Start, End = End });

        Assert.Equal("stale", HealthWorld.Reason(result));
        Assert.Null((await w.ActivityAsync(id)).HealthStart);
    }

    [Fact]
    public async Task ATypedLength_Wins_BeforeAndAfter()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        await w.SendAsync(id, Start, End);

        await w.Progression.UpdateActivityDurationAsync(id, 45);

        Assert.Equal(45, (await w.DetailAsync(id)).DurationMinutes);
        Assert.Equal("typed", HealthWorld.Reason(await w.SendAsync(id, Start, End + TimeSpan.FromMinutes(5))));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(30, 0)]
    [InlineData(0, 25 * 60)]
    [InlineData(100, 180)]
    [InlineData(-3000, -2940)]
    public async Task TimesThatCannotBeRight_AreRefused(int fromMinutes, int toMinutes)
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);

        var result = await w.SendAsync(
            id, SessionHistoryWorld.Evening.AddMinutes(fromMinutes), SessionHistoryWorld.Evening.AddMinutes(toMinutes));

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task AnotherTimeZone_IsTheSameMoment()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        var berlin = TimeSpan.FromHours(2);

        Assert.IsType<NoContentResult>(await w.SendAsync(id, Start.ToOffset(berlin), End.ToOffset(berlin).AddMilliseconds(400)));
        var stored = await w.ActivityAsync(id);
        Assert.Equal((Start, End, TimeSpan.Zero), (stored.HealthStart, stored.HealthEnd, stored.HealthStart!.Value.Offset));
        Assert.IsType<NoContentResult>(await w.SendAsync(id, Start, End));
        Assert.Equal(stored.Revision, (await w.ActivityAsync(id)).Revision);
    }

    [Fact]
    public async Task OneWorkout_CannotCountOnTwoActivities()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var first = await w.ClimbAsync();
        w.After(TimeSpan.FromHours(5));
        var secondStart = w.Clock.GetUtcNow();
        var second = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        var shared = SessionHistoryWorld.Evening.AddHours(3);
        Assert.IsType<NoContentResult>(await w.SendAsync(first, Start, shared));

        Assert.Equal("overlap", HealthWorld.Reason(await w.SendAsync(second, shared.AddMinutes(-1), secondStart.AddHours(1))));
        Assert.IsType<NoContentResult>(await w.SendAsync(second, shared, secondStart.AddHours(1)));
    }

    [Theory]
    [InlineData("2026-03-10T18:00:00Z", true)]
    [InlineData("2026-03-10T19:00:00.250+01:00", true)]
    [InlineData("2026-03-10T18:00:00", false)]
    [InlineData("2026-03-10", false)]
    public void ATime_NeedsItsOffset(string time, bool read)
    {
        var body = $"{{\"revision\":1,\"start\":\"{time}\",\"end\":\"2026-03-10T20:00:00Z\"}}";
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var error = Record.Exception(() => JsonSerializer.Deserialize<HealthTimeRequest>(body, web));

        Assert.Equal(read, error is null);
        Assert.True(error is null or JsonException);
    }

    [Fact]
    public void ABodyWithoutItsFields_IsNotRead()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<HealthOptInRequest>("{}", web));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<HealthTimeRequest>("{\"revision\":1}", web));
    }
}
