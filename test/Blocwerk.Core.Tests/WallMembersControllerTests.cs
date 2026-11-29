// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Membership;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/walls/{w}/members</c> and <c>/hold-links</c>: the wall page's member list to members, the link
/// reminder's numbers to admins and moderators, and 404 for anyone who is not on the wall.
/// </summary>
public sealed class WallMembersControllerTests
{
    [Fact]
    public async Task AMember_SeesTheMembersInJoinOrder_WithRolesAndTheOwnerMarked()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var moderator = await h.AddMemberAsync("mod@test", WallRole.Moderator);
        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);

        var ok = Assert.IsType<OkObjectResult>(await Controller(h).GetMembers(h.WallId, default));

        var members = Assert.IsType<List<WallMemberResponse>>(ok.Value);
        Assert.Equal([h.Owner.Id, moderator.Id, h.ActingUser.Id], members.Select(m => m.UserId));
        Assert.True(members[0].IsOwner);
        Assert.Equal("Admin", members[0].Role);
        Assert.Equal("Moderator", members[1].Role);
        Assert.Equal("Member", members[2].Role);
        Assert.Equal("mod@test", members[1].Name);
    }

    [Fact]
    public async Task AnOutsider_Gets404_OnBothRoutes()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await MeProfileControllerTests.AddUserAsync(h, "outsider@test");

        Assert.IsType<NotFoundResult>(await Controller(h).GetMembers(h.WallId, default));
        Assert.IsType<NotFoundResult>(await Controller(h).GetHoldLinks(h.WallId, default));
        Assert.IsType<NotFoundResult>(await Controller(h).GetMembers(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task APlainMember_GetsThePairs_WithoutTheLinkNumbers_AModeratorGetsBoth()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (a, b, c) = (Guid.Parse("00000000-0000-0000-0000-00000000000a"), Guid.Parse("00000000-0000-0000-0000-00000000000b"), Guid.Parse("00000000-0000-0000-0000-00000000000c"));
        var links = new List<HoldLinkPair> { new(c, a), new(a, b) };

        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);
        var member = Answer(await Controller(h, links).GetHoldLinks(h.WallId, default));
        Assert.Null(member.PanelCount);
        Assert.Null(member.LinkCount);
        Assert.Null(member.LinksFinalized);
        Assert.Equal(new[] { new[] { a, b }, new[] { c, a } }, member.Pairs);

        h.ActingUser = await h.AddMemberAsync("mod@test", WallRole.Moderator);
        var mod = Answer(await Controller(h, links).GetHoldLinks(h.WallId, default));
        Assert.Equal((0, 0, false), (mod.PanelCount, mod.LinkCount, mod.LinksFinalized));
        Assert.Equal(member.Pairs, mod.Pairs);
    }

    [Fact]
    public async Task AWallWithoutLinks_AnswersNoPairs()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);

        Assert.Empty(Answer(await Controller(h).GetHoldLinks(h.WallId, default)).Pairs);
    }

    [Fact]
    public async Task TheDeviceRoutes_RemoveAndLeave_WithTheServicesRules()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var other = await h.AddMemberAsync("other@test", WallRole.Member);
        var service = WallMembershipServiceTests.Service(h);

        h.ActingUser = member;
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(await Controller(h).RemoveMember(h.WallId, other.Id, service, default)).StatusCode);
        Assert.IsType<NoContentResult>(await Controller(h).Leave(h.WallId, service, default));
        Assert.IsType<NotFoundResult>(await Controller(h).Leave(h.WallId, service, default));

        h.ActingUser = h.Owner;
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(await Controller(h).Leave(h.WallId, service, default)).StatusCode);
        Assert.IsType<NotFoundObjectResult>(await Controller(h).RemoveMember(h.WallId, member.Id, service, default));
        Assert.IsType<NoContentResult>(await Controller(h).RemoveMember(h.WallId, other.Id, service, default));
    }

    [Fact]
    public async Task TheLinkCount_CountsOnlyLinksBetweenLiveHoldsOfLivePanels()
    {
        var wallId = Guid.NewGuid();
        var (a, b, c, old) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var panelA = Panel(live: true);
        var panelB = Panel(live: true);
        var panels = Substitute.For<IWallPanelService>();
        panels.GetPanelsAsync(wallId).Returns([panelA, panelB, Panel(live: false)]);
        panels.GetPanelHoldsAsync(wallId, panelA.Id, false).Returns([Hold(a), Hold(c)]);
        panels.GetPanelHoldsAsync(wallId, panelB.Id, false).Returns([Hold(b)]);

        IReadOnlyList<HoldLinkPair> links = [new(a, b), new(c, b), new(old, b)];

        var counted = await WallHoldLinkCount.CountAsync(panels, wallId, linksFinalized: true, links);

        Assert.Equal((2, 2, true), (counted.PanelCount, counted.LinkCount, counted.LinksFinalized));
        Assert.Equal(3, counted.Pairs.Count); // the count leaves the superseded link out, the pairs keep it (the reconciler uses it)
        Assert.Contains(counted.Pairs, p => p.SequenceEqual(new[] { old, b }));
    }

    [Fact]
    public async Task OnePanel_CountsNoLinks()
    {
        var wallId = Guid.NewGuid();
        var panels = Substitute.For<IWallPanelService>();
        panels.GetPanelsAsync(wallId).Returns([Panel(live: true)]);

        var counted = await WallHoldLinkCount.CountAsync(panels, wallId, false, []);

        Assert.Equal((1, 0, false), (counted.PanelCount, counted.LinkCount, counted.LinksFinalized));
    }

    [Fact]
    public async Task AMembershipChangedMeanwhile_Is409_OnLeaveAndOnRemove()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var racing = Substitute.For<IWallMembershipService>();
        racing.LeaveAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new DbUpdateConcurrencyException()));
        racing.RemoveMemberAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new DbUpdateConcurrencyException()));

        Assert.Equal(StatusCodes.Status409Conflict, Assert.IsType<ConflictObjectResult>(await Controller(h).RemoveMember(h.WallId, member.Id, racing, default)).StatusCode);
        h.ActingUser = member;
        Assert.Equal(StatusCodes.Status409Conflict, Assert.IsType<ConflictObjectResult>(await Controller(h).Leave(h.WallId, racing, default)).StatusCode);
    }

    [Fact]
    public async Task Leave_PassesTheClipChoiceThrough_DeletingByDefault()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var membership = Substitute.For<IWallMembershipService>();
        h.ActingUser = member;

        await Controller(h).Leave(h.WallId, membership, default);
        await Controller(h).Leave(h.WallId, membership, default, deleteBetaVideos: false);

        await membership.Received(1).LeaveAsync(h.WallId, true, Arg.Any<CancellationToken>());
        await membership.Received(1).LeaveAsync(h.WallId, false, Arg.Any<CancellationToken>());
    }

    private static WallPanelInfo Panel(bool live) => new(Guid.NewGuid(), 0, 0, live, false, 0, false);

    private static PanelHold Hold(Guid id) => new(id, 0.5, 0.5, 0.01, null, HoldCategory.Hand);

    private static WallHoldLinksResponse Answer(IActionResult result) =>
        Assert.IsType<WallHoldLinksResponse>(Assert.IsType<OkObjectResult>(result).Value);

    private static WallMembersController Controller(WallTestHarness h, IReadOnlyList<HoldLinkPair>? links = null)
    {
        var panels = Substitute.For<IWallPanelService>();
        panels.GetPanelsAsync(Arg.Any<Guid>()).Returns(new List<WallPanelInfo>());
        panels.GetHoldLinksAsync(Arg.Any<Guid>()).Returns(links ?? []);
        return new(h.DbContextFactory, h.CurrentUser, h.WallService, panels)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
    }
}
