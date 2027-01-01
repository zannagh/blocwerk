// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.Public.AccessRequestKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// Request Access on the web, against the service's own rules: the requester's own state, and the admins' "Requests" card with
/// its four decisions. Only the wall's owner and admins see the queue; with nothing waiting the card renders nothing.
/// </summary>
public sealed class RequestAccessWebTests
{
    [Fact]
    public async Task TheRequester_SeesRequestSent_AfterAsking_AndAsksOnlyOnce()
    {
        using var h = await PublicWallAsync();
        var sam = await StrangerAsync(h, "sam");
        var model = new RequestAccessModel(ServiceAs(h, sam));

        await model.LoadAsync(h.WallId);
        Assert.Equal(AccessRequestPhase.CanRequest, model.Phase);

        await model.AskAsync(h.WallId, "  I climb Tuesdays ");
        await model.AskAsync(h.WallId, "again");

        Assert.Equal(AccessRequestPhase.Pending, model.Phase);
        Assert.StartsWith("Request sent", RequestAccessModel.Line(AccessRequestPhase.Pending), StringComparison.Ordinal);
        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal(("I climb Tuesdays", null, true), (row.Note, row.ShownName, row.ShowsAccount));
    }

    [Fact]
    public async Task TheForm_SaysItShowedTheAccount_OnlyWhenItDid()
    {
        var wall = Guid.NewGuid();
        var service = Substitute.For<IWallAccessRequestService>();
        service.MyStateAsync(wall, Arg.Any<CancellationToken>()).Returns(new AccessRequestState(AccessRequestPhase.CanRequest));
        service.RequestAsync(wall, null, null, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(new AccessRequestState(AccessRequestPhase.Pending));
        var model = new RequestAccessModel(service);

        await model.LoadAsync(wall);
        await model.AskAsync(wall, null);

        await service.Received(1).RequestAsync(wall, null, null, false, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(AccessRequestAction.Decline)]
    [InlineData(AccessRequestAction.DeclineAndBlock)]
    public async Task ADeclineAndABlock_ReadTheSame_NotAccepted(AccessRequestAction action)
    {
        using var h = await PublicWallAsync();
        var sam = await StrangerAsync(h, "sam");
        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        var queue = await LoadedQueueAsync(h, h.Owner);

        Assert.Null(await queue.DecideAsync(h.WallId, Assert.Single(queue.Pending), action));

        var model = new RequestAccessModel(ServiceAs(h, sam));
        await model.LoadAsync(h.WallId);
        Assert.Equal(AccessRequestPhase.NotAccepted, model.Phase);
        Assert.Equal("Your request was not accepted.", RequestAccessModel.Line(model.Phase.Value));
    }

    [Fact]
    public async Task AMember_AndAWallThatIsNotPublic_ReadAsTheyAre()
    {
        using var h = await PublicWallAsync();
        var member = await h.AddMemberAsync("max", WallRole.Member);
        var stranger = await StrangerAsync(h, "sam");

        var asMember = new RequestAccessModel(ServiceAs(h, member));
        await asMember.LoadAsync(h.WallId);
        await PublicReadKit.FlagAsync(h, h.WallId, false);
        var asStranger = new RequestAccessModel(ServiceAs(h, stranger));
        await asStranger.LoadAsync(h.WallId);

        Assert.Equal(AccessRequestPhase.AlreadyMember, asMember.Phase);
        Assert.Null(asStranger.Phase);
    }

    [Theory]
    [InlineData(AccessRequestAction.Approve, WallRole.Member)]
    [InlineData(AccessRequestAction.ApproveAsGuest, WallRole.Guest)]
    public async Task AnApproval_MakesTheRequesterThatRole_AndLeavesTheQueue(AccessRequestAction action, WallRole role)
    {
        using var h = await PublicWallAsync();
        var sam = await StrangerAsync(h, "sam");
        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        var queue = await LoadedQueueAsync(h, h.Owner);

        Assert.Null(await queue.DecideAsync(h.WallId, Assert.Single(queue.Pending), action));

        Assert.Equal(role, await RoleAsync(h, sam.Id));
        Assert.Empty(queue.Pending);
    }

    [Fact]
    public async Task ARequestAnotherAdminDecidedFirst_ShowsTheServicesLine_AndLeavesTheList()
    {
        using var h = await PublicWallAsync();
        var sam = await StrangerAsync(h, "sam");
        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        var queue = await LoadedQueueAsync(h, h.Owner);
        var item = Assert.Single(queue.Pending);
        await ServiceAs(h, h.Owner).DecideAsync(h.WallId, item.Id, AccessRequestAction.Decline);

        var line = await queue.DecideAsync(h.WallId, item, AccessRequestAction.Approve);

        Assert.Equal(WallAccessRequestService.AlreadyDecided, line);
        Assert.Empty(queue.Pending);
        Assert.Null(await RoleAsync(h, sam.Id));
    }

    [Fact]
    public async Task TheCard_ShowsTheQueueToTheOwnerAndAnAdmin_AndNothingToAMemberOrAStranger()
    {
        using var h = await PublicWallAsync();
        var admin = await h.AddMemberAsync("ada", WallRole.Admin);
        var member = await h.AddMemberAsync("max", WallRole.Member);
        var stranger = await StrangerAsync(h, "sam");
        await ServiceAs(h, stranger).RequestAsync(h.WallId, "Hello from Leeds", "Sam from Leeds");

        foreach (var who in new[] { h.Owner, admin })
        {
            var html = await RenderCardAsync(h, who);
            foreach (var text in new[] { "Requests (1)", "Sam from Leeds", "Hello from Leeds", "Approve as member", "Approve as guest", "Decline", "Decline and block" })
            {
                Assert.Contains(text, html, StringComparison.Ordinal);
            }

            Assert.DoesNotContain("secret.example", html, StringComparison.Ordinal);
        }

        foreach (var who in new[] { member, stranger })
        {
            Assert.Equal(string.Empty, (await RenderCardAsync(h, who)).Trim());
        }
    }

    [Fact]
    public async Task TheCard_ShowsTheAddress_OfSomebodyWhoWasTold()
    {
        using var h = await PublicWallAsync();
        await ServiceAs(h, await StrangerAsync(h, "sam")).RequestAsync(h.WallId, null, null, showsAccount: true);

        var html = await RenderCardAsync(h, h.Owner);

        Assert.Contains("sam@secret.example (not confirmed)", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name they gave", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCard_MarksANameTheRequesterTyped_AndNotAnAccountsOwnName()
    {
        using var h = await PublicWallAsync();
        var typed = await StrangerAsync(h, "sam");
        var sharing = await StrangerAsync(h, "kim", sharesInfo: true);
        await ServiceAs(h, typed).RequestAsync(h.WallId, null, "Famous Climber");
        await ServiceAs(h, sharing).RequestAsync(h.WallId, null, "Ignored");

        var html = await RenderCardAsync(h, h.Owner);

        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(html, "name they gave").Count);
        Assert.Contains("Famous Climber", html, StringComparison.Ordinal);
        Assert.Contains("kim", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Ignored", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCard_OffersReport_AndAsksBeforeDeclineAndBlock()
    {
        using var h = await PublicWallAsync();
        await ServiceAs(h, await StrangerAsync(h, "sam")).RequestAsync(h.WallId, null, null, showsAccount: true);

        var html = await RenderCardAsync(h, h.Owner);

        Assert.Contains(">Report</button>", html, StringComparison.Ordinal);
        Assert.Contains("Decline and block", html, StringComparison.Ordinal);
        Assert.Equal("request", Blocwerk.Web.Components.Shared.ReportReasonText.Noun(ReportTargetKind.AccessRequest));
    }

    [Fact]
    public async Task ARefusalThatIsNotAlreadyDecided_KeepsTheRow_ShowsTheLine_AndReadsTheQueueAgain()
    {
        using var h = await PublicWallAsync();
        var sam = await StrangerAsync(h, "sam");
        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        var queue = await LoadedQueueAsync(h, h.Owner);
        await using (var db = h.CreateContext())
        {
            var user = await db.Users.FindAsync(sam.Id);
            user!.SuspendedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        var line = await queue.DecideAsync(h.WallId, Assert.Single(queue.Pending), AccessRequestAction.Approve);

        Assert.Equal("This person's account is not active any more.", line);
        Assert.Single(queue.Pending);
        Assert.Equal(line, queue.Message);
        Assert.Null(await RoleAsync(h, sam.Id));
    }

    [Fact]
    public async Task TheLastRefusal_StaysVisible_WhenTheLastRowGoes_AndAClearedQueueHidesTheCard()
    {
        using var h = await PublicWallAsync();
        await ServiceAs(h, await StrangerAsync(h, "sam")).RequestAsync(h.WallId, null, null, showsAccount: true);
        var queue = await LoadedQueueAsync(h, h.Owner);
        var item = Assert.Single(queue.Pending);
        await ServiceAs(h, h.Owner).DecideAsync(h.WallId, item.Id, AccessRequestAction.Decline);

        await queue.DecideAsync(h.WallId, item, AccessRequestAction.Approve);

        Assert.Empty(queue.Pending);
        Assert.Equal(WallAccessRequestService.AlreadyDecided, queue.Message);
        Assert.True(queue.Visible);
        Assert.False((await LoadedQueueAsync(h, h.Owner)).Visible);
    }

    [Fact]
    public async Task TheCard_IsHiddenWhenNothingWaits()
    {
        using var h = await PublicWallAsync();

        Assert.Equal(string.Empty, (await RenderCardAsync(h, h.Owner)).Trim());
    }

    [Fact]
    public async Task TheCard_ListsABlockedAccountWithUnblock_AlsoWhenNobodyWaits()
    {
        using var h = await PublicWallAsync();
        var sam = await StrangerAsync(h, "sam", sharesInfo: true);
        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        await ServiceAs(h, h.Owner).DecideAsync(h.WallId, await PendingIdAsync(h, sam.Id), AccessRequestAction.DeclineAndBlock);

        var html = await RenderCardAsync(h, h.Owner);

        Assert.Contains("Blocked from asking", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Unblock sam\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Names are not checked", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRequestPage_ReadsTheRequestersOwnState()
    {
        using var h = await PublicWallAsync();
        var sam = await StrangerAsync(h, "sam");

        var before = await RenderPageAsync(h, sam);
        await ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        var pending = await RenderPageAsync(h, sam);
        await ServiceAs(h, h.Owner).DecideAsync(h.WallId, await PendingIdAsync(h, sam.Id), AccessRequestAction.DeclineAndBlock);
        var declined = await RenderPageAsync(h, sam);

        Assert.DoesNotContain("Name to show", before, StringComparison.Ordinal);
        Assert.Contains("admins will see your name and e-mail address.", before.Replace("&#x27;", "'"), StringComparison.Ordinal);
        Assert.Contains("sam@secret.example (not confirmed)", before, StringComparison.Ordinal);
        Assert.Contains("Note (optional)", before, StringComparison.Ordinal);
        Assert.Contains("Request sent", pending, StringComparison.Ordinal);
        Assert.DoesNotContain("<textarea", pending, StringComparison.Ordinal);
        Assert.Contains("not accepted", declined, StringComparison.Ordinal);
        Assert.DoesNotContain("block", declined, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<WallTestHarness> PublicWallAsync()
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        return h;
    }

    private static async Task<AccessRequestQueue> LoadedQueueAsync(WallTestHarness h, User who)
    {
        var queue = new AccessRequestQueue(ServiceAs(h, who));
        await queue.LoadAsync(h.WallId);
        return queue;
    }

    private static Task<string> RenderCardAsync(WallTestHarness h, User who) =>
        RenderAsync<WallRequestsCard>(h, who, new() { [nameof(WallRequestsCard.WallId)] = h.WallId });

    private static Task<string> RenderPageAsync(WallTestHarness h, User who) =>
        RenderAsync<RequestAccessPanel>(h, who, new() { [nameof(RequestAccessPanel.WallId)] = h.WallId });

    private static async Task<string> RenderAsync<T>(WallTestHarness h, User who, Dictionary<string, object?> parameters)
        where T : IComponent
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWallAccessRequestService>(ServiceAs(h, who));
        services.AddSingleton(Substitute.For<Microsoft.JSInterop.IJSRuntime>());
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }
}
