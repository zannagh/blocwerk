// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.DeviceSetterFixture;

namespace Blocwerk.Core.Tests;

/// <summary>Setting a circuit: lap grades on create and revise, left alone when not sent, removed by an empty list.</summary>
public sealed class BoulderLapsSettingTests
{
    [Fact]
    public async Task ACreate_StoresTheLapGrades_InTheScalesSpelling()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();

        var circuit = BoulderId(Applied(await Controller(h).Create(h.WallId, Create(holds, change: r => r.LapGrades = ["6c", " 7A+ "]))));
        var plain = BoulderId(Applied(await Controller(h).Create(h.WallId, Create(holds, change: r => r.LapGrades = []))));

        Assert.Equal(["6C", "7A+"], (await ReadAsync(h, circuit)).LapGrades);
        Assert.Null((await ReadAsync(h, plain)).LapGrades);
    }

    [Fact]
    public async Task ARevise_KeepsLapGradesItDoesNotSend_AndRemovesThemWithAnEmptyList()
    {
        using var h = new WallTestHarness();
        var id = await CircuitAsync(h);

        Applied(await Controller(h).Revise(h.WallId, id, Json($$"""{ "clientRequestId": "{{Key()}}", "grade": "6B" }""")));
        var kept = await ReadAsync(h, id);
        Applied(await Controller(h).Revise(h.WallId, id, Json($$"""{ "clientRequestId": "{{Key()}}", "lapGrades": [] }""")));
        var removed = await ReadAsync(h, id);

        Assert.Equal(["6C", "7A"], kept.LapGrades);
        Assert.Null(removed.LapGrades);
    }

    /// <summary>No grade, no circuit, also from an older app that knows nothing of laps.</summary>
    [Fact]
    public async Task ClearingTheGrade_ClearsTheLapGrades()
    {
        using var h = new WallTestHarness();
        var id = await CircuitAsync(h);

        Applied(await Controller(h).Revise(h.WallId, id, Json($$"""{ "clientRequestId": "{{Key()}}", "grade": "" }""")));

        var cleared = await ReadAsync(h, id);
        Assert.Equal((null, null), (cleared.Grade, cleared.LapGrades));
    }

    [Fact]
    public async Task AQueuedSaveWithAnUnknownLapGrade_IsRefusedForGood()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        var queue = new OfflineBouldersController(h.BoulderService, h.CurrentUser, h.WallHoldTypes);

        var answer = Assert.IsType<ObjectResult>(await queue.Create(new CreateBoulderRequest
        {
            Id = Guid.NewGuid(), WallId = h.WallId, Name = "Loop", Grade = "6A", LapGrades = ["hard"],
            Holds = [new BoulderHoldDto { HoldId = holds[0].Id }], ClientRequestId = Guid.NewGuid(),
        }));

        Assert.Equal((400, new OfflineActionError("Unknown grade 'hard'.", true)), (answer.StatusCode, answer.Value));
    }

    [Fact]
    public void TheLapGrades_FollowTheScale_AndComeBackAsTheyWere()
    {
        List<string> font = ["6A", "6B+", "project"];

        var v = LapGrades.InScale(font, font: false);

        Assert.Equal(["V2", "V4+", "project"], v);
        Assert.Equal(font, LapGrades.InScale(v, font: true, before: font));
        Assert.Equal(["6A", "6C", "project"], LapGrades.InScale(["V2", "V5", "project"], font: true, before: font));
        Assert.Equal(["6A"], LapGrades.InScale(["6A"], font: true));
    }

    [Fact]
    public async Task ARevisionOfTheLapGradesAlone_IsNoReplay()
    {
        using var h = new WallTestHarness();
        var id = await CircuitAsync(h);

        await h.BoulderService.ReviseBoulderAsync(id, null, lapGrades: ["6C", "7A", "7B"]);

        Assert.Equal(["6C", "7A", "7B"], (await ReadAsync(h, id)).LapGrades);
    }

    [Theory]
    [InlineData("5", "6A,nonsense", "Unknown grade 'nonsense'.")]
    [InlineData("", "6A", "Set a grade for one lap first.")]
    [InlineData("5", "6A", null)]
    [InlineData("5", "4", null)]
    [InlineData("", "", null)]
    public void LapGrades_AreRefusedWithAReason(string grade, string laps, string? error) =>
        Assert.Equal(error, LapGrades.Error(grade, laps.Split(',', StringSplitOptions.RemoveEmptyEntries)));

    [Fact]
    public async Task TooManyLaps_AreRefused_AndNothingIsSaved()
    {
        using var h = new WallTestHarness();
        var id = await CircuitAsync(h);
        var most = Enumerable.Repeat("7A", LapGrades.MaxGradedLaps - 1).ToList();

        await h.BoulderService.ReviseBoulderAsync(id, null, lapGrades: most);
        await Assert.ThrowsAsync<UserFacingException>(
            () => h.BoulderService.ReviseBoulderAsync(id, null, name: "Longer", lapGrades: [.. most, "7A"]));

        var stored = await ReadAsync(h, id);
        Assert.Equal(most, stored.LapGrades);
        Assert.NotEqual("Longer", stored.Name);
    }

    [Fact]
    public void AFormKeptAcrossADeploy_BringsTheLapGradesBack_AndAnOlderOneHasNone()
    {
        Assert.Equal(["6A"], BoulderFormSnapshot.TryParse("""{ "name": "Loop", "lapGrades": ["6A"] }""")!.LapGrades);
        Assert.Null(BoulderFormSnapshot.TryParse("""{ "name": "Loop" }""")!.LapGrades);
    }

    private static async Task<Guid> CircuitAsync(WallTestHarness h)
    {
        var holds = await h.SeedWallAsync();
        return BoulderId(Applied(await Controller(h).Create(h.WallId, Create(holds, change: r => r.LapGrades = ["6C", "7A"]))));
    }

    private static async Task<Boulder> ReadAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Boulders.SingleAsync(b => b.Id == id);
    }
}
