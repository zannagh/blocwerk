// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>The companion app's grade discussion routes.</summary>
public sealed class DeviceGradeDiscussionControllerTests
{
    [Fact]
    public async Task AVoterPosts_TheSetterAnswers_AndTheDecisionClosesIt()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        Assert.Null(Discussion(await Controller(s, anna).Get(h.WallId, s.BoulderId, 1, false, default)));
        await s.VoteAsync(anna, "6B");

        Refused(await Controller(s, ben).Post(h.WallId, s.BoulderId, new DeviceGradeDiscussionRequest("Me too."), default), 403);
        Refused(await Controller(s, anna).Post(h.WallId, s.BoulderId, new DeviceGradeDiscussionRequest("  "), default), 400);
        var posted = Discussion(await Controller(s, anna).Post(h.WallId, s.BoulderId, new DeviceGradeDiscussionRequest("Harder.", 1, Guid.NewGuid()), default))!;
        Assert.Equal((true, true, "Harder."), (posted.IsOpen, posted.CanPost, Assert.Single(posted.Messages).Text));

        var answered = Discussion(await Controller(s, s.Setter).Post(h.WallId, s.BoulderId, new DeviceGradeDiscussionRequest("Wet sloper."), default))!;
        Assert.Equal([false, true], answered.Messages.Select(m => m.IsDecider));
        Refused(await Controller(s, ben).Delete(h.WallId, s.BoulderId, answered.Messages[0].Id, 1, default), 404);

        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision("6B"));
        var closed = Discussion(await Controller(s, anna).Get(h.WallId, s.BoulderId, 1, false, default))!;
        Assert.Equal((false, 2, 0), (closed.IsOpen, closed.MessageCount, closed.Messages.Count));
        Refused(await Controller(s, anna).Post(h.WallId, s.BoulderId, new DeviceGradeDiscussionRequest("Late."), default), 409);
        Assert.Equal(2, Discussion(await Controller(s, anna).Get(h.WallId, s.BoulderId, 1, true, default))!.Messages.Count);
    }

    [Fact]
    public async Task AnybodyOffTheWall_GetsA404()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");

        Assert.IsType<NotFoundResult>(await Controller(s, anna).Get(Guid.NewGuid(), s.BoulderId, 1, false, default));
    }

    private static GradeDisputeThread? Discussion(IActionResult result) =>
        Assert.IsType<DeviceGradeDiscussion>(Assert.IsType<OkObjectResult>(result).Value).Discussion;

    private static void Refused(IActionResult result, int status) =>
        Assert.Equal(status, result is StatusCodeResult plain ? plain.StatusCode : Assert.IsType<ObjectResult>(result).StatusCode);

    private static DeviceGradeDiscussionController Controller(GradeVoteScenario s, User user)
    {
        var threads = s.Discussions(user);
        var h = s.Harness;
        return new DeviceGradeDiscussionController(h.DbContextFactory, h.CurrentUser, h.BoulderService, threads)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
    }
}
