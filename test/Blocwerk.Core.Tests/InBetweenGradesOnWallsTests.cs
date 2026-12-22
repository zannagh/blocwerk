// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The wall's switch for in-between grades: a moderator turns it on, boulders then take them, and turned off again they keep
/// what they have. A form filled in earlier is never refused: it is saved with the easier neighbour, and says so.
/// </summary>
public sealed class InBetweenGradesOnWallsTests
{
    [Theory]
    [InlineData(WallRole.Member, false)]
    [InlineData(WallRole.Moderator, true)]
    [InlineData(WallRole.Admin, true)]
    public async Task AModeratorOrAbove_TurnsItOn(WallRole role, bool may)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        h.ActingUser = await h.AddMemberAsync("someone@test", role);

        var refused = await Record.ExceptionAsync(() => h.WallService.SetInBetweenGradesAsync(h.WallId, true));

        Assert.Equal(may, refused is null);
        await using var db = h.CreateContext();
        Assert.Equal(may, (await db.Walls.SingleAsync(w => w.Id == h.WallId)).AllowInBetweenGrades);
    }

    [Fact]
    public async Task OnSuchAWall_BoulderLapsAndProposals_TakeThem()
    {
        using var h = new WallTestHarness();
        var hold = await AllowedAsync(h);

        var circuit = await h.BoulderService.CreateBoulderAsync(h.WallId, "Half", "6B+/6C", [hold], lapGrades: ["6c/6c+"]);
        var other = await h.BoulderService.CreateBoulderAsync(h.WallId, "Whole", "6B", [hold]);
        await h.BoulderService.ReviseBoulderAsync(other.Id, null, grade: "V4+/5");
        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);
        await h.AttemptService.LogAttemptAsync(other.Id, AttemptType.Send);
        await h.BoulderService.ProposeGradeAsync(other.Id, "6B/6B+");

        Assert.Equal(("6B+/6C", "6C/6C+"), await GradesAsync(h, circuit.Id));
        Assert.Equal(("V4+/5", null), await GradesAsync(h, other.Id));
    }

    [Fact]
    public async Task SwitchedOff_ABoulderKeepsItsOwn_AlsoWrittenInTheOtherScale_ButTakesNoOther()
    {
        using var h = new WallTestHarness();
        var hold = await AllowedAsync(h);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Half", "6B+/6C", [hold], lapGrades: ["6C/6C+"]);
        await h.WallService.SetInBetweenGradesAsync(h.WallId, false);

        await h.BoulderService.ReviseBoulderAsync(boulder.Id, null, name: "Renamed", grade: "V4+/5", lapGrades: ["6C/6C+"]);
        var variant = await h.BoulderService.CreateBoulderAsync(h.WallId, "Variant", "6B+/6C", [hold], variantOfBoulderId: boulder.Id);

        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.ReviseBoulderAsync(boulder.Id, null, grade: "6A/6A+"));
        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.CreateBoulderAsync(h.WallId, "New", "6B+/6C", [hold]));
        Assert.Equal(("6B+/6C", "6C/6C+"), await GradesAsync(h, boulder.Id));
        Assert.Equal(("6B+/6C", null), await GradesAsync(h, variant.Id));
    }

    [Theory]
    [InlineData("6B+/6C", "6B+")]
    [InlineData("V4+/5", "V4+")]
    public async Task AQueuedCreate_AfterTheSwitchWentOff_IsSavedWithTheEasierNeighbour_AndSaysSo(string sent, string stored)
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        var request = new CreateBoulderRequest
        {
            Id = Guid.NewGuid(), WallId = h.WallId, Name = "Late", Grade = sent, LapGrades = ["6C/6C+", "7A"],
            Holds = [new BoulderHoldDto { HoldId = holds[0].Id }], ClientRequestId = Guid.NewGuid(),
        };

        var first = Notice(await Queue(h).Create(request));
        var replay = Notice(await Queue(h).Create(request));

        Assert.Equal((stored, "6C,7A"), await GradesAsync(h, request.Id));
        Assert.Contains("whole grades only", first, StringComparison.Ordinal);
        Assert.Equal(first, replay);
    }

    [Fact]
    public async Task AQueuedRevise_IsLoweredToo_AndAWholeGradeSaysNothing()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Live", "6A", [new BoulderHoldInput(holds[0].Id)]);
        ReviseBoulderRequest Request(string grade) => new()
        {
            Name = "Live", Grade = grade, Holds = [new BoulderHoldDto { HoldId = holds[0].Id }], ClientRequestId = Guid.NewGuid(),
        };

        Assert.NotNull(Notice(await Queue(h).Revise(boulder.Id, Request("6B+/6C"))));
        Assert.Equal(("6B+", null), await GradesAsync(h, boulder.Id));
        Assert.Null(Notice(await Queue(h).Revise(boulder.Id, Request("6C"))));
        Assert.Equal(("6C", null), await GradesAsync(h, boulder.Id));
    }

    /// <summary>The app and the offline client read the switch from the wall's document: members, share links and the public.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheWallDocument_SaysIt(bool allowed)
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        await using (var db = f.Harness.CreateContext())
        {
            var wall = await db.Walls.FirstAsync(w => w.Id == f.WallId);
            (wall.AllowInBetweenGrades, wall.IsPublic) = (allowed, true);
            await db.SaveChangesAsync();
        }

        f.Caller = f.Member;
        var member = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall);
        f.Kiosk.IsKiosk.Returns(false);
        f.Caller = null;
        var visitor = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall);

        Assert.Equal((allowed, allowed), (member.InBetweenGrades, visitor.InBetweenGrades));
    }

    private static OfflineBouldersController Queue(WallTestHarness h) => new(h.BoulderService, h.CurrentUser, h.WallHoldTypes);

    internal static string? Notice(IActionResult result)
    {
        var body = Assert.IsType<OfflineActionResponse>(Assert.IsType<OkObjectResult>(result).Value);
        return (string?)body.Result!.GetType().GetProperty("notice")!.GetValue(body.Result);
    }

    private static async Task<BoulderHoldInput> AllowedAsync(WallTestHarness h)
    {
        var holds = await h.SeedWallAsync();
        await h.WallService.SetInBetweenGradesAsync(h.WallId, true);
        return new BoulderHoldInput(holds[0].Id);
    }

    private static async Task<(string? Grade, string? Laps)> GradesAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        Boulder boulder = await db.Boulders.SingleAsync(b => b.Id == id);
        return (boulder.Grade, boulder.LapGrades is { } laps ? string.Join(',', laps) : null);
    }
}
