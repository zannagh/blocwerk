// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>The companion app's grade vote routes.</summary>
public sealed class DeviceGradeVotesControllerTests
{
    [Fact]
    public async Task AClimberVotes_AndASetterMoves_WithWhatEachSaw()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");

        var before = Block(await Controller(s, climber).Get(h.WallId, s.BoulderId, default));
        Assert.Equal((1, "6A", false, true, false), (before.Lap, before.SetGrade, before.Disputed, before.CanVote, before.CanDecide));
        Assert.Equal(("5+", "6A+"), (before.Below?.Grade, before.Above?.Grade));

        Refused(await Controller(s, climber).Put(h.WallId, s.BoulderId, new DeviceGradeVoteRequest("6A+", null), default), 409);
        Refused(await Controller(s, climber).Put(h.WallId, s.BoulderId, new DeviceGradeVoteRequest(null, "6A"), default), 400);
        Refused(await Controller(s, climber).Put(h.WallId, s.BoulderId, new DeviceGradeVoteRequest("6Z", "6A"), default), 400);
        var voted = Block(await Controller(s, climber).Put(h.WallId, s.BoulderId, new DeviceGradeVoteRequest("6A+", "6A"), default));
        Assert.Equal((true, "6A+"), (voted.Disputed, voted.Mine?.Grade));

        IReadOnlyList<DeviceGradeVoteSeen> seen = [new("6A+", 1)];
        Refused(await Controller(s, climber).Decide(h.WallId, s.BoulderId, new DeviceGradeDecisionRequest("move", "6A+", "6A", seen), default), 403);
        Refused(await Controller(s, s.Setter).Put(h.WallId, s.BoulderId, new DeviceGradeVoteRequest("6A+", "6A"), default), 403);
        Refused(await Controller(s, s.Setter).Decide(h.WallId, s.BoulderId, new DeviceGradeDecisionRequest("move", null, "6A", seen), default), 400);
        Refused(await Controller(s, s.Setter).Decide(h.WallId, s.BoulderId, new DeviceGradeDecisionRequest("keep", null, "6A", null), default), 400);
        Refused(await Controller(s, s.Setter).Decide(h.WallId, s.BoulderId, new DeviceGradeDecisionRequest("keep", null, "6A", [null!]), default), 400);
        Refused(await Controller(s, s.Setter).Decide(h.WallId, s.BoulderId, new DeviceGradeDecisionRequest("keep", null, "6A", [new(null!, 1)]), default), 400);
        Refused(await Controller(s, s.Setter).Decide(h.WallId, s.BoulderId, new DeviceGradeDecisionRequest("keep", null, "6A", []), default), 409);
        var moved = Block(await Controller(s, s.Setter).Decide(h.WallId, s.BoulderId, new DeviceGradeDecisionRequest("move", "6A+", "6A", seen), default));
        Assert.Equal(("6A+", false), (moved.SetGrade, moved.Disputed));

        Assert.Null(Block(await Controller(s, climber).Delete(h.WallId, s.BoulderId)).Mine);
        Assert.IsType<NotFoundResult>(await Controller(s, climber).Get(Guid.NewGuid(), s.BoulderId, default));
    }

    private static GradeVoteBlock Block(IActionResult result) =>
        Assert.Single(Assert.IsType<DeviceGradeVotes>(Assert.IsType<OkObjectResult>(result).Value).Laps);

    private static void Refused(IActionResult result, int status) => Assert.Equal(status, Assert.IsType<ObjectResult>(result).StatusCode);

    private static DeviceGradeVotesController Controller(GradeVoteScenario s, User user)
    {
        var votes = s.As(user);
        var h = s.Harness;
        return new DeviceGradeVotesController(h.DbContextFactory, h.CurrentUser, h.BoulderService, votes)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
    }
}
