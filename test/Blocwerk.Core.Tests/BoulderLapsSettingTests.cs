// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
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

        // An older app that knows nothing of laps: even clearing the grade goes through.
        Applied(await Controller(h).Revise(h.WallId, id, Json($$"""{ "clientRequestId": "{{Key()}}", "grade": "" }""")));
        var cleared = await ReadAsync(h, id);
        Applied(await Controller(h).Revise(h.WallId, id, Json($$"""{ "clientRequestId": "{{Key()}}", "lapGrades": [] }""")));
        var removed = await ReadAsync(h, id);

        Assert.Null(cleared.Grade);
        Assert.Equal(["6C", "7A"], cleared.LapGrades);
        Assert.Null(removed.LapGrades);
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
