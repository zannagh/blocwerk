// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.DeviceSetterFixture;

namespace Blocwerk.Core.Tests;

/// <summary>No wall allows in-between grades yet, so nothing stores one, although the scale can read them.</summary>
public sealed class InBetweenGradesRefusedTests
{
    [Theory]
    [InlineData("6B+/6C")]
    [InlineData("V4+/5")]
    [InlineData(" 6B+/6C ")]
    public async Task TheAppsCreateAndRevise_RefuseOne(string grade)
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        var id = BoulderId(Applied(await Controller(h).Create(h.WallId, Create(holds))));

        Refused(await Controller(h).Create(h.WallId, Create(holds, change: r => r.Grade = grade)), 400);
        Refused(await Controller(h).Revise(h.WallId, id, Json($$"""{ "clientRequestId": "{{Key()}}", "grade": "{{grade}}" }""")), 400);

        await using var db = h.CreateContext();
        Assert.Equal("6B+", (await db.Boulders.SingleAsync()).Grade);
    }

    /// <summary>The web form and the offline queue reach the service directly, past the app routes' checks.</summary>
    [Fact]
    public async Task TheService_RefusesOne_OnCreate_Revise_AndProposal()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        var hold = new BoulderHoldInput(holds[0].Id);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Whole", "6B", [hold]);

        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.CreateBoulderAsync(h.WallId, "Half", "6B+/6C", [hold]));
        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.ReviseBoulderAsync(boulder.Id, null, grade: "V4+/5"));
        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);
        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.ProposeGradeAsync(boulder.Id, "6B+/6C"));

        await using var db = h.CreateContext();
        Assert.Equal("6B", (await db.Boulders.SingleAsync()).Grade);
        Assert.False(await db.GradeProposals.AnyAsync());
    }

    [Theory]
    [InlineData("6B+/6C")]
    [InlineData("6b+/6c")]
    public async Task ACircuitsLaps_AreNeverOne(string grade)
    {
        using var h = new WallTestHarness();
        var hold = new BoulderHoldInput((await h.SeedWallAsync())[0].Id);
        var circuit = await h.BoulderService.CreateBoulderAsync(h.WallId, "Circuit", "6B", [hold], lapGrades: ["6C"]);

        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.CreateBoulderAsync(h.WallId, "Half", "6B", [hold], lapGrades: [grade]));
        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.ReviseBoulderAsync(circuit.Id, null, lapGrades: [grade]));

        await using var db = h.CreateContext();
        Assert.Equal(["6C"], (await db.Boulders.SingleAsync()).LapGrades);
    }

    [Theory]
    [InlineData("6B+/6C")]
    [InlineData("V4+/5")]
    public async Task AGymClimb_IsNeverOne(string grade)
    {
        using var h = new WallTestHarness();

        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => GymKit.AscentsAs(h, h.Owner).LogAsync(Guid.NewGuid(), grade, AttemptType.Send));

        Assert.Equal(GymAscentService.GradeMessage, refused.Message);
    }
}
