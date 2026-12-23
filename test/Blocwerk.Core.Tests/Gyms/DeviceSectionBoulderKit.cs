// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The companion app's routes of a boulder in a gym's section, as one person calls them.</summary>
internal sealed class DeviceSectionBoulderKit
{
    private readonly WallTestHarness h;
    private readonly ICurrentUserService current = Substitute.For<ICurrentUserService>();

    public DeviceSectionBoulderKit(WallTestHarness h, User who)
    {
        this.h = h;
        current.GetCurrentUserAsync().Returns(who);
        Climber = new ClimberKit(h, who);
        var sections = SectionBoulderServiceTests.BouldersAs(h, who);
        Gyms = GymKit.ServiceAs(h, who);
        Boulders = new DeviceGymBouldersController(sections, current) { ControllerContext = Context() };
        Videos = new DeviceGymBetaVideosController(sections, Climber.Videos, current, new DeviceWriteReceiptService(h.DbContextFactory))
        {
            ControllerContext = Context(),
        };
        var votes = new GradeVoteService(h.DbContextFactory, current, NullLogger<GradeVoteService>.Instance);
        Votes = new DeviceGymGradeVotesController(sections, votes) { ControllerContext = Context() };
    }

    public ClimberKit Climber { get; }

    public Blocwerk.Core.Gyms.GymService Gyms { get; }

    public DeviceGymBouldersController Boulders { get; }

    public DeviceGymBetaVideosController Videos { get; }

    public DeviceGymGradeVotesController Votes { get; }

    public static T Ok<T>(IActionResult result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result).Value);

    public static int Status(IActionResult result) => Assert.IsAssignableFrom<ObjectResult>(result).StatusCode ?? 200;

    public Task<IActionResult> GetAsync(SectionWorld w, Guid? gymId = null, Guid? boulderId = null) =>
        Boulders.Get(gymId ?? w.GymId, boulderId ?? w.BoulderId, Gyms, Climber.Attempts, Climber.Feedback);

    public Task<IActionResult> CommentsAsync(SectionWorld w, int limit = 10) =>
        Boulders.Comments(w.GymId, w.BoulderId, Climber.Comments, limit);

    public Task<IActionResult> UploadAsync(SectionWorld w, Guid? clientRequestId = null)
    {
        var settings = new BlocwerkSettings();
        Videos.ControllerContext = Context();
        Videos.ControllerContext.HttpContext.Request.ContentLength = 10;
        return Videos.Upload(
            w.GymId, w.BoulderId, clientRequestId, h.BetaStorage, new BetaVideoQuota(h.DbContextFactory, current, settings), settings,
            NullLoggerFactory.Instance, CancellationToken.None);
    }

    /// <summary>Every route on the boulder, by name, with calls that change nothing for somebody refused.</summary>
    public Dictionary<string, Func<Task<IActionResult>>> Routes(SectionWorld w) => new()
    {
        ["boulder"] = () => GetAsync(w),
        ["comments"] = () => CommentsAsync(w),
        ["videos"] = () => Videos.List(w.GymId, w.BoulderId),
        ["upload"] = () => UploadAsync(w),
        ["delete video"] = () => Videos.Delete(w.GymId, w.BoulderId, Guid.NewGuid(), null),
        ["votes"] = () => Votes.Get(w.GymId, w.BoulderId),
        ["vote"] = () => Votes.Put(w.GymId, w.BoulderId, new DeviceGradeVoteRequest("6A", null)),
        ["take back"] = () => Votes.Delete(w.GymId, w.BoulderId),
        ["decide"] = () => Votes.Decide(w.GymId, w.BoulderId, new DeviceGradeDecisionRequest("keep", null, null, [])),
    };

    private static ControllerContext Context() =>
        new() { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } };
}
