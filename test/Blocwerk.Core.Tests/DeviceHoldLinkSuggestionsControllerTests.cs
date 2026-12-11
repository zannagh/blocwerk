// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldLinks;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.HoldLinkSuggestionServiceTests;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/walls/{w}/hold-link-suggestions</c>: the pending suggestions, Link and Not the same, for wall admins, through
/// the web's suggestion service.
/// </summary>
public sealed class DeviceHoldLinkSuggestionsControllerTests
{
    [Fact]
    public async Task AnAdmin_ListsTheSuggestion_AndLinkingItLeavesNone()
    {
        using var h = new WallTestHarness();
        var (a, b, _) = await SeedAsync(h, (1000, 1000), (1030, 1010));

        var listed = Answer(await Controller(h).List(h.WallId, default));
        var view = Assert.Single(listed.Suggestions);
        Assert.Equal(HoldLinkPairSuggestion.Key(a, b), (view.A.HoldId, view.B.HoldId));

        Assert.Empty(Answer(await Controller(h).Link(h.WallId, new(b, a), default)).Suggestions);
        await using var db = h.CreateContext();
        Assert.Single(db.HoldLinks);
    }

    [Fact]
    public async Task NotTheSame_IsRemembered()
    {
        using var h = new WallTestHarness();
        var (a, b, _) = await SeedAsync(h, (1000, 1000), (1030, 1010));
        await Controller(h).List(h.WallId, default);

        Assert.Empty(Answer(await Controller(h).Reject(h.WallId, new(a, b), default)).Suggestions);
        Assert.Empty(Answer(await Controller(h).List(h.WallId, default)).Suggestions);
        await using var db = h.CreateContext();
        Assert.Empty(db.HoldLinks);
        Assert.Equal(HoldLinkSuggestionStatus.Rejected, (await db.HoldLinkSuggestions.SingleAsync()).Status);
    }

    [Fact]
    public async Task ALinkWithoutAPendingSuggestion_Is409_AndAMissingBody400()
    {
        using var h = new WallTestHarness();
        var (a, b, _) = await SeedAsync(h, (1000, 1000), (1400, 1000));

        Assert.IsType<ConflictObjectResult>(await Controller(h).Link(h.WallId, new(a, b), default));
        Assert.IsType<BadRequestObjectResult>(await Controller(h).Link(h.WallId, null, default));
        Assert.IsType<BadRequestObjectResult>(await Controller(h).Reject(h.WallId, new(a, Guid.Empty), default));
        Assert.IsType<BadRequestObjectResult>(await Controller(h).Link(h.WallId, new(a, a), default));
        Assert.IsType<BadRequestObjectResult>(await Controller(h).Reject(h.WallId, new(b, b), default));
        await using var db = h.CreateContext();
        Assert.Empty(db.HoldLinks);
    }

    [Theory]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Member)]
    public async Task ANonAdmin_Gets403_AndAnOutsider404(WallRole role)
    {
        using var h = new WallTestHarness();
        var (a, b, _) = await SeedAsync(h, (1000, 1000), (1030, 1010));
        h.ActingUser = await h.AddMemberAsync("someone@test", role);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(await Controller(h).List(h.WallId, default)).StatusCode);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(await Controller(h).Link(h.WallId, new(a, b), default)).StatusCode);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(await Controller(h).Reject(h.WallId, new(a, b), default)).StatusCode);

        h.ActingUser = await MeProfileControllerTests.AddUserAsync(h, "outsider@test");
        Assert.IsType<NotFoundResult>(await Controller(h).List(h.WallId, default));
        Assert.IsType<NotFoundResult>(await Controller(h).Link(h.WallId, new(a, b), default));
        Assert.IsType<NotFoundResult>(await Controller(h).Reject(h.WallId, new(a, b), default));
        await using var db = h.CreateContext();
        Assert.Empty(db.HoldLinks);
    }

    [Fact]
    public async Task AWriteThatSucceeded_Is204_WhenTheListCannotBeReadAfterIt()
    {
        using var h = new WallTestHarness();
        var (a, b, _) = await SeedAsync(h, (1000, 1000), (1030, 1010));
        var failing = Substitute.For<IHoldLinkSuggestionService>();
        failing.ListAsync(h.WallId, Arg.Any<CancellationToken>()).Returns(Task.FromException<IReadOnlyList<HoldLinkSuggestionView>>(new InvalidOperationException("boom")));
        var controller = new DeviceHoldLinkSuggestionsController(failing, h.DbContextFactory, h.CurrentUser, NullLogger<DeviceHoldLinkSuggestionsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };

        Assert.IsType<NoContentResult>(await controller.Reject(h.WallId, new(a, b), default));
        await failing.Received(1).RejectAsync(h.WallId, a, b, Arg.Any<CancellationToken>());
        Assert.Equal(StatusCodes.Status500InternalServerError, Assert.IsType<ObjectResult>(await controller.List(h.WallId, default)).StatusCode);
    }

    private static DeviceHoldLinkSuggestions Answer(IActionResult result) =>
        Assert.IsType<DeviceHoldLinkSuggestions>(Assert.IsType<OkObjectResult>(result).Value);

    private static DeviceHoldLinkSuggestionsController Controller(WallTestHarness h) =>
        new(NewService(h), h.DbContextFactory, h.CurrentUser, NullLogger<DeviceHoldLinkSuggestionsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
}
