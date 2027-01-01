// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services.Inventory;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Pages.Sessions;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// Nobody loses a wall or a gym they belong to when a gym is hidden; a suspended account reads what nobody reads; one
/// tap logs one climb; and the Core checks that learned the gym role each hold for the gym's own people only.
/// </summary>
public sealed class GymReachAndRoleFixTests
{
    [Fact]
    public async Task AMemberKeepsAGymsWallOnHomeWalls_AMaintainerKeepsAHiddenGym_AStrangerGetsNeither()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (admin, stranger) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "stranger"));
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var (gymId, _) = await GymKit.GymAsync(h, "Kellerwand", (admin, GymRole.Admin));
        await GymKit.PutWallIntoAsync(h, gymId);
        await GymKit.HideAsync(h, gymId);

        // /walls: the member's row keeps the wall there; the gym's admin reads it without a row and finds it through the gym.
        Assert.Equal([h.WallId], (await HomeWallsAsync(h, member)).Select(w => w.Id));
        Assert.Equal([h.WallId], (await HomeWallsAsync(h, h.Owner)).Select(w => w.Id));
        h.ActingUser = admin;
        Assert.Equal([h.WallId], (await h.WallService.GetMyWallsAsync()).Select(w => w.Id));
        Assert.Empty(await HomeWallsAsync(h, admin));
        Assert.Empty(await HomeWallsAsync(h, stranger));

        // /gyms: hidden, the gym is in no list and no search, and still on its maintainer's page, marked.
        var own = Assert.Single(await GymKit.ServiceAs(h, admin).MineAsync());
        Assert.Equal((gymId, true, (GymRole?)GymRole.Admin), (own.Id, own.IsHidden, own.MyRole));
        Assert.Empty((await GymKit.ServiceAs(h, admin).ListAsync(0, 20)).Gyms);
        var mine = await GymPageKit.RenderAsync<GymList>(h, admin, "gyms");
        Assert.Contains($"href=\"/gyms/{gymId}\"", mine.Html, StringComparison.Ordinal);
        Assert.Contains("hidden</span>", mine.Html, StringComparison.Ordinal);
        Assert.Equal([h.WallId], (await GymKit.ServiceAs(h, admin).WallsAsync(gymId)).Select(w => w.Id));

        foreach (var outsider in new[] { stranger, member })
        {
            Assert.Empty(await GymKit.ServiceAs(h, outsider).MineAsync());
            var page = await GymPageKit.RenderAsync<GymList>(h, outsider, "gyms");
            Assert.DoesNotContain("Kellerwand", page.Html + page.State(), StringComparison.Ordinal);
        }

        Assert.Empty(await GymKit.ServiceAs(h, null).MineAsync());
    }

    [Fact]
    public async Task ASuspendedAccount_ReadsWhatNobodyReads_NeverThroughItsOwnRole_AndWritesNothing()
    {
        using var h = new WallTestHarness();
        var suspended = await GymKit.AccountAsync(h, "suspended", suspended: true);
        var ((open, _), (hidden, _)) = (await GymKit.GymAsync(h, "Blockhaus", (suspended, GymRole.Admin)), await GymKit.GymAsync(h, "Kellerwand", (suspended, GymRole.Admin)));
        await GymKit.HideAsync(h, hidden);

        // The account as a request carries it: the real current-user service, not a stand-in that hands the user over.
        var real = MeProfileControllerTests.RealCurrentUser(h, suspended);
        var gyms = GymKit.ServiceWith(h, real, PublicWallsSwitch.On);

        var read = await gyms.GetAsync(open);
        Assert.Equal(("Blockhaus", (GymRole?)null, false), (read!.Name, read.MyRole, read.IsOwner));
        Assert.Null(await gyms.GetAsync(hidden));
        Assert.Equal([open], (await gyms.ListAsync(0, 20)).Gyms.Select(g => g.Id));
        Assert.Empty(await gyms.MineAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => gyms.WallsAsync(hidden));

        // The gym service decides the same by itself, also when the account is handed to it.
        var handed = GymKit.ServiceAs(h, suspended);
        Assert.Null((await handed.GetAsync(open))!.MyRole);
        Assert.Null(await handed.GetAsync(hidden));
        Assert.Empty(await handed.MineAsync());

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => gyms.CreateAsync(GymKit.Draft));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => gyms.UpdateAsync(open, GymKit.Draft));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => gyms.MembersAsync(open));
        var closed = GymKit.ServiceWith(h, real, PublicWallsSwitch.Off);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => closed.GetAsync(open));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => closed.ListAsync(0, 20));
    }

    [Fact]
    public async Task OneTap_LogsOneClimb_AndATapThatFailed_SendsItsKeyAgain()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        var ascents = Substitute.For<IGymAscentService>();
        ascents.ListMineAsync(default, default, default).ReturnsForAnyArgs(new GymAscentPage([], null));
        var saving = new TaskCompletionSource<GymAscent>();
        var keys = new List<Guid?>();
        ascents.LogAsync(default, default, default, default, default, default).ReturnsForAnyArgs(call =>
        {
            keys.Add(call.ArgAt<Guid?>(4));
            return saving.Task;
        });
        var logger = (await GymPageKit.RenderAsync<GradeLogger>(h, sam, $"gyms/{gymId}", new() { [nameof(GradeLogger.GymId)] = gymId }, ascents: ascents))
            .The<GradeLogger>();

        var first = logger.LogAsync(new GradeTick("6B", AttemptType.Send));

        // A second tap that did not return at once would wait for the first save, which only ends below.
        await logger.LogAsync(new GradeTick("6B", AttemptType.Send)).WaitAsync(TimeSpan.FromSeconds(10));
        await logger.LogAsync(new GradeTick("6C", AttemptType.Send)).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(keys);

        // The save fails: the same grade tapped again is the same climb, another grade a new one.
        saving.SetException(new TimeoutException());
        await first;
        saving = new TaskCompletionSource<GymAscent>();
        saving.SetResult(new GymAscent { Grade = "6B" });
        await logger.LogAsync(new GradeTick("6B", AttemptType.Send));
        await logger.LogAsync(new GradeTick("6B", AttemptType.Send));
        await logger.LogAsync(new GradeTick("6C", AttemptType.Send));

        Assert.Equal(4, keys.Count);
        Assert.Equal(keys[0], keys[1]);
        Assert.Equal(4, keys.Distinct().Count() + 1);
        Assert.All(keys, k => Assert.NotEqual(Guid.Empty, k!.Value));
    }

    [Fact]
    public async Task AGymsAdmin_DecidesWhoJoinsItsWall_ItsModeratorAndAnotherGymsAdminDoNot()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (admin, moderator) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "mod"));
        var (sam, kim) = (await AccessRequestKit.StrangerAsync(h, "sam"), await AccessRequestKit.StrangerAsync(h, "kim"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin), (moderator, GymRole.Moderator));
        var (_, otherAdmin) = await GymKit.GymAsync(h, "Other");
        await GymKit.PutWallIntoAsync(h, gymId);
        await AccessRequestKit.ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true);
        await AccessRequestKit.ServiceAs(h, kim).RequestAsync(h.WallId, null, null, showsAccount: true);
        var samsRequest = await AccessRequestKit.PendingIdAsync(h, sam.Id);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => AccessRequestKit.ServiceAs(h, moderator).DecideAsync(h.WallId, samsRequest, AccessRequestAction.Approve));
        await Assert.ThrowsAsync<AccessRequestsUnavailableException>(() => AccessRequestKit.ServiceAs(h, otherAdmin).DecideAsync(h.WallId, samsRequest, AccessRequestAction.Approve));
        await Assert.ThrowsAsync<AccessRequestsUnavailableException>(() => AccessRequestKit.ServiceAs(h, otherAdmin).PendingAsync(h.WallId));
        Assert.Null(await AccessRequestKit.RoleAsync(h, sam.Id));

        Assert.Equal(2, (await AccessRequestKit.ServiceAs(h, admin).PendingAsync(h.WallId)).Count);
        await AccessRequestKit.ServiceAs(h, admin).DecideAsync(h.WallId, samsRequest, AccessRequestAction.Approve);
        Assert.Equal(WallRole.Member, await AccessRequestKit.RoleAsync(h, sam.Id));

        // A maintainer of the gym is on the wall already: they have nothing to ask for.
        var asked = await AccessRequestKit.ServiceAs(h, moderator).RequestAsync(h.WallId, null, null, showsAccount: true);
        Assert.Equal(AccessRequestPhase.AlreadyMember, asked.Phase);
    }

    [Fact]
    public async Task AGymsMaintainer_UploadsABetaVideo_AndGetsTheHoldEditorLink_OthersDoNot()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        var (admin, moderator, stranger) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin), (moderator, GymRole.Moderator));
        var (_, otherAdmin) = await GymKit.GymAsync(h, "Other");
        await GymKit.PutWallIntoAsync(h, gymId);
        var member = await h.AddMemberAsync("plain@test", WallRole.Member);

        foreach (var maintainer in new[] { admin, moderator })
        {
            await w.VideosFor(maintainer).EnsureCanUploadAsync(w.BoulderId);
            Assert.True(await CanEditHoldsAsync(h, maintainer));
        }

        foreach (var outsider in new[] { stranger, otherAdmin })
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => w.VideosFor(outsider).EnsureCanUploadAsync(w.BoulderId));
            Assert.Equal("Only wall members can do this", refused.Message);
            Assert.False(await CanEditHoldsAsync(h, outsider));
        }

        Assert.False(await CanEditHoldsAsync(h, member));
    }

    private static async Task<List<Wall>> HomeWallsAsync(WallTestHarness h, User who)
    {
        h.ActingUser = who;
        return WallBrowse.HomeWalls(await h.WallService.GetMyWallsAsync(), who.Id);
    }

    private static async Task<bool> CanEditHoldsAsync(WallTestHarness h, User who)
    {
        h.ActingUser = who;
        return (await new WallHoldInventoryReader(h.DbContextFactory, h.CurrentUser, Substitute.For<IKioskContext>()).ReadAsync(h.WallId, null)).CanEditHolds;
    }
}
