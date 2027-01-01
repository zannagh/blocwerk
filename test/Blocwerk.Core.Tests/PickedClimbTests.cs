// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>A climb logged at a picked date, from the web card and through the API: stored as picked, and no sign of climbing now.</summary>
public sealed class PickedClimbTests
{
    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public async Task TheWebCard_StoresTheClockTimeAsPicked(DateTimeKind kind)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);

        var stored = await PickedClimb.LogAsync(h.AttemptService, boulder, AttemptType.Flash, new DateTime(2026, 12, 2, 0, 15, 0, kind));

        Assert.True(stored.TimeIsWallClock);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 0, 15, 0, TimeSpan.Zero), stored.Timestamp);
        Assert.Equal(AttemptType.Flash, stored.Type);
    }

    [Fact]
    public async Task TheWebCard_KeepsTheLapsOfACircuit()
    {
        var attempts = Attempts();

        await PickedClimb.LogAsync(attempts, Guid.NewGuid(), AttemptType.Send, new DateTime(2026, 12, 2, 0, 15, 0), laps: 3);

        await attempts.Received(1).LogAttemptAsync(
            Arg.Any<Guid>(), AttemptType.Send, null, null, Arg.Any<DateTimeOffset?>(), startsSession: false, timeIsWallClock: true, laps: 3);
    }

    [Fact]
    public async Task TheWebCard_StartsNoSession()
    {
        var attempts = Attempts();

        await PickedClimb.LogAsync(attempts, Guid.NewGuid(), AttemptType.Send, new DateTime(2026, 12, 2, 0, 15, 0));

        await attempts.Received(1).LogAttemptAsync(
            Arg.Any<Guid>(), AttemptType.Send, null, null, Arg.Any<DateTimeOffset?>(), startsSession: false, timeIsWallClock: true);
    }

    /// <summary>The boulder page has one way to log at a picked time, and it is the one tested here.</summary>
    [Fact]
    public void TheBoulderPage_LogsAPickedTimeThroughThisOnly()
    {
        var walls = Path.Combine(Root(), "src", "Blocwerk.Web", "Components", "Pages", "Walls");
        var parts = Directory.GetFiles(walls, "BoulderDetail*").Concat(Directory.GetFiles(Path.Combine(walls, "BoulderPage")));
        var page = string.Concat(parts.Select(File.ReadAllText));

        Assert.Contains("PickedClimb.LogAsync(AttemptService, BoulderId, type, _backdateTime, _backdate?.Laps)", page, StringComparison.Ordinal);
        Assert.DoesNotContain("AttemptService.LogAttemptAsync(", page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(null, true)]
    public async Task TheApi_StartsNoSessionForAPickedTime(bool? picked, bool startsSession)
    {
        var attempts = Attempts();
        var request = new LogAttemptApiRequest
        {
            BoulderId = Guid.NewGuid(), Type = AttemptType.Send, Timestamp = DateTimeOffset.UtcNow, TimeIsWallClock = picked,
        };

        Assert.IsType<OkObjectResult>(await new MeAttemptsController(attempts).Log(request));

        await attempts.Received(1).LogAttemptAsync(
            request.BoulderId, AttemptType.Send, null, null, request.Timestamp, startsSession, timeIsWallClock: picked == true);
    }

    [Fact]
    public async Task TheApi_RefusesAPickedTimeWithoutATime_AndStoresNothing()
    {
        var attempts = Attempts();
        var request = new LogAttemptApiRequest { BoulderId = Guid.NewGuid(), Type = AttemptType.Send, TimeIsWallClock = true };

        Assert.IsType<BadRequestObjectResult>(await new MeAttemptsController(attempts).Log(request));

        Assert.Empty(attempts.ReceivedCalls());
    }

    private static IAttemptService Attempts()
    {
        var attempts = Substitute.For<IAttemptService>();
        attempts.LogAttemptAsync(default, default).ReturnsForAnyArgs(new Attempt());
        return attempts;
    }

    private static string Root([CallerFilePath] string here = "") => new FileInfo(here).Directory!.Parent!.Parent!.FullName;
}
