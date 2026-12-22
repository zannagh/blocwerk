// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Circuits in the documents and the API: the lap grades for everybody who sees the boulder, the laps on the reader's own
/// marks, on every logged row and in the log request. A boulder that is no circuit is written as before.
/// </summary>
public sealed class BoulderLapsApiTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheBouldersDocument_CarriesTheLapGrades_ForMembersAndForThePublic(bool asPublic)
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        await MakeCircuitAsync(f.Harness, f.PublishedId);
        if (asPublic)
        {
            await using var db = f.Harness.CreateContext();
            (await db.Walls.SingleAsync(w => w.Id == f.WallId)).IsPublic = true;
            await db.SaveChangesAsync();
            f.Kiosk.IsKiosk.Returns(false);
        }

        f.Caller = asPublic ? null : f.Member;

        var document = await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders);

        Assert.Equal(["6A", "6B"], document.Boulders.Single(b => b.Id == f.PublishedId).LapGrades);
        var plain = document.Boulders.Single(b => b.Id == f.HistoricId);
        Assert.Null(plain.LapGrades);
        Assert.DoesNotContain("lapGrades", JsonSerializer.Serialize(plain, DataDocumentSchema.Options));
    }

    [Fact]
    public async Task TheReadersMarks_CarryTheMostLapsOfASendOrFlash()
    {
        using var f = new MineDocumentFixture();
        await f.SeedAsync();
        await using (var db = f.Docs.Harness.CreateContext())
        {
            db.Attempts.AddRange(
                new Attempt { BoulderId = f.Docs.PublishedId, UserId = f.Member.Id, Type = AttemptType.Send, Laps = 3 },
                new Attempt { BoulderId = f.Docs.PublishedId, UserId = f.Member.Id, Type = AttemptType.Flash, Laps = 2 },
                new Attempt { BoulderId = f.Docs.PublishedId, UserId = f.Setter.Id, Type = AttemptType.Send, Laps = 9 });
            await db.SaveChangesAsync();
        }

        var ticks = (await f.MineAsync()).Ticks.ToDictionary(t => t.BoulderId);

        Assert.Equal(3, ticks[f.Docs.PublishedId].MaxLaps);
        Assert.Null(ticks[f.Docs.HistoricId].MaxLaps);
    }

    [Fact]
    public async Task LoggedLaps_ComeBackInTheAnswer_InTheOwnList_AndInTheBouldersHistory()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var circuit = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        await MakeCircuitAsync(h, circuit);
        var mine = new MeAttemptsController(h.AttemptService);

        var logged = Value<AttemptResponse>(await mine.Log(new LogAttemptApiRequest { BoulderId = circuit, Type = AttemptType.Send, Laps = 2 }));
        var own = Assert.Single(Value<List<AttemptResponse>>(await mine.GetMine(h.WallId)));
        var history = Assert.Single(Value<List<BoulderAscentResponse>>(
            await new WallBoulderAttemptsController(h.BoulderService, h.AttemptService, h.CurrentUser, h.DbContextFactory).GetAttempts(h.WallId, circuit)));

        Assert.Equal((2, 2, 2), (logged.Laps, own.Laps, history.Laps));
    }

    [Fact]
    public async Task APickedDateAndLaps_AreBothKept_AndStartNoSession()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var circuit = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        await MakeCircuitAsync(h, circuit);
        var request = new LogAttemptApiRequest
        {
            BoulderId = circuit,
            Type = AttemptType.Send,
            Timestamp = new DateTimeOffset(2026, 12, 2, 0, 15, 0, TimeSpan.FromHours(1)),
            TimeIsWallClock = true,
            Laps = 3,
        };

        Assert.IsType<OkObjectResult>(await new MeAttemptsController(h.AttemptService).Log(request));

        await using var db = h.CreateContext();
        var stored = await db.Attempts.SingleAsync();
        Assert.Equal(
            (new DateTimeOffset(2026, 12, 2, 0, 15, 0, TimeSpan.Zero), (bool?)true, (int?)3),
            (stored.Timestamp, stored.TimeIsWallClock, stored.Laps));
    }

    [Fact]
    public async Task LapsOutOfRange_AreABadRequest_AndNothingIsLogged()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var circuit = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        await MakeCircuitAsync(h, circuit);
        var mine = new MeAttemptsController(h.AttemptService);

        foreach (var laps in new[] { 0, LapGrades.MaxLoggedLaps + 1 })
        {
            Assert.IsType<BadRequestObjectResult>(await mine.Log(new LogAttemptApiRequest { BoulderId = circuit, Type = AttemptType.Send, Laps = laps }));
        }

        await using var db = h.CreateContext();
        Assert.False(await db.Attempts.AnyAsync());
    }

    private static T Value<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static async Task MakeCircuitAsync(WallTestHarness h, Guid boulderId)
    {
        await using var db = h.CreateContext();
        (await db.Boulders.SingleAsync(b => b.Id == boulderId)).LapGrades = ["6A", "6B"];
        await db.SaveChangesAsync();
    }
}
