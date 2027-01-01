// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// A gym's admin or moderator has no member row on its walls. The web still knows the role they hold there
/// (<see cref="WallStandings"/>), never shows them the guest view of a wall they run, and never treats them as a
/// read-only guest; nobody gets more than the role gives, and the role stays inside its gym.
/// </summary>
public sealed class GymRoleOnWallsWebTests
{
    [Fact]
    public async Task APageKnowsTheGymRole_OnTheGymsWalls_AndNowhereElse()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        var (admin, moderator, stranger) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "stranger"));
        var guestWhoModerates = await h.AddMemberAsync("guest-mod@test", WallRole.Guest);
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin), (moderator, GymRole.Moderator), (guestWhoModerates, GymRole.Moderator));
        var (otherGym, otherOwner) = await GymKit.GymAsync(h, "Other");
        var standings = new WallStandings(h.DbContextFactory);

        // A home wall: a role in some gym gives nothing on it.
        var home = await WallAsync(h);
        Assert.All(new[] { admin, moderator, stranger, otherOwner }, u => Assert.False(Of(standings, home, u).IsMember));
        Assert.True(Of(standings, home, h.Owner).IsAdmin);

        await GymKit.PutWallIntoAsync(h, gymId);
        var inGym = await WallAsync(h);
        Assert.Equal((true, true, false), Flags(Of(standings, inGym, admin)));
        Assert.Equal((false, true, false), Flags(Of(standings, inGym, moderator)));
        Assert.Equal((false, true, false), Flags(Of(standings, inGym, guestWhoModerates)));
        Assert.Equal((false, false, false), Flags(Of(standings, inGym, stranger)));
        Assert.False(Of(standings, inGym, stranger).IsMember);

        // Another gym's maintainer is a stranger here, and this gym's admin is one on that gym's wall.
        Assert.False(Of(standings, inGym, otherOwner).IsMember);
        await GymKit.PutWallIntoAsync(h, otherGym);
        Assert.False(Of(standings, await WallAsync(h), admin).IsMember);
        Assert.True(Of(standings, await WallAsync(h), otherOwner).IsAdmin);
    }

    [Fact]
    public async Task TheKioskPicker_OffersAGymsWallToItsAdmin_NotToItsModerator()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (admin, moderator) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "mod"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin), (moderator, GymRole.Moderator));
        await GymKit.PutWallIntoAsync(h, gymId);
        var approver = new KioskPairingApprover(
            h.ApiKeyService, h.CurrentUser, h.WallService, new KioskPairingRegistry(), NullLogger<KioskPairingApprover>.Instance, new WallStandings(h.DbContextFactory));

        h.ActingUser = admin;
        Assert.Equal([h.WallId], (await approver.GetAdministeredWallsAsync()).Select(x => x.Id));
        h.ActingUser = moderator;
        Assert.Empty(await approver.GetAdministeredWallsAsync());
    }

    [Fact]
    public void ThePagesThatGateOnAWallRole_AskTheOneHelper_AndReadNoMemberRowThemselves()
    {
        var root = FeedBulkSiteScanner.RepoRoot();
        var direct = new Regex(@"Role\s*==\s*WallRole\.(Admin|Moderator|Guest)|Members\.Any\(m => m\.UserId == user\.Id && m\.Role");
        var walls = Path.Combine(root, "src", "Blocwerk.Web", "Components", "Pages", "Walls");
        var parts = Directory.GetFiles(Path.Combine(walls, "BoulderPage")).Concat(Directory.GetFiles(Path.Combine(walls, "WallPage")))
            .Concat(Directory.GetFiles(walls, "WallDetail*")).ToList();
        Assert.All(parts, part => Assert.False(direct.IsMatch(File.ReadAllText(part)), part + " reads the wall role itself; ask WallStandings"));
        foreach (var file in new[] { "Components/Pages/Walls/BoulderDetail.Route.cs", "Components/Pages/Walls/BoulderRevise.razor", "Components/Pages/Walls/WallDetail.ReadWall.cs",
                     "Components/Pages/Walls/WallMarkerPlanner.razor.cs", "State/KioskPairingApprover.cs" })
        {
            var source = File.ReadAllText(Path.Combine(root, "src", "Blocwerk.Web", file));
            Assert.False(direct.IsMatch(source), file + " reads the wall role itself; ask WallStandings");
            // Asked about the page's own wall and the person signed in, wherever it is asked: of a loaded wall, or by the
            // page's wall id for whoever is signed in (the boulder page, which loads no wall).
            var asked = Regex.Matches(source, @"tandings\.(OfAsync|ReadAsync)\(([^)]*)\)").Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();
            Assert.NotEmpty(asked);
            Assert.All(asked, a => Assert.Matches(a.Item1 == "OfAsync" ? @"^_?wall, (user\.Id|_currentUserId)$" : @"^WallId, CurrentUserService$", a.Item2));
        }
    }

    [Fact]
    public async Task OnlyAStranger_GetsTheGuestViewOfAGymsWall()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        var (admin, moderator, stranger) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin), (moderator, GymRole.Moderator));
        var (_, otherOwner) = await GymKit.GymAsync(h, "Other");

        // Public through its gym alone: the wall's own flag is off.
        await w.SetPublicAsync(false);
        await GymKit.PutWallIntoAsync(h, gymId);
        var reader = Reader(h, h.CurrentUser);

        foreach (var maintainer in new[] { admin, moderator, owner })
        {
            h.ActingUser = maintainer;
            Assert.False(await reader.IsGuestAsync(h.WallId));
        }

        foreach (var outsider in new[] { stranger, otherOwner })
        {
            h.ActingUser = outsider;
            Assert.True(await reader.IsGuestAsync(h.WallId));
        }

        Assert.True(await Reader(h, VisitorContentWorld.Nobody()).IsGuestAsync(h.WallId));

        // A hidden gym opens nothing: nobody is a guest of its wall, and only its maintainers read it at all.
        await GymKit.HideAsync(h, gymId);
        foreach (var anybody in new[] { admin, moderator, stranger })
        {
            h.ActingUser = anybody;
            Assert.False(await reader.IsGuestAsync(h.WallId));
        }

        Assert.False(await Reader(h, VisitorContentWorld.Nobody()).IsGuestAsync(h.WallId));
        await using var asStranger = h.CreateContext();
        asStranger.CurrentUserId = stranger.Id;
        Assert.False(await asStranger.Walls.AnyAsync(x => x.Id == h.WallId));
    }

    [Fact]
    public async Task AGuestOfAWall_WhoModeratesItsGym_IsNoGuest_AndAGymsMaintainerPassesTheMemberGuard()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        var (admin, stranger) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "stranger"));
        var (both, guest) = (await h.AddMemberAsync("guest-mod@test", WallRole.Guest), await h.AddMemberAsync("guest@test", WallRole.Guest));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin), (both, GymRole.Moderator));
        var (_, otherOwner) = await GymKit.GymAsync(h, "Other", (guest, GymRole.Moderator));

        // Before the wall is in the gym, the guest row decides.
        Assert.True(await IsGuestAsync(h, both));
        await GymKit.PutWallIntoAsync(h, gymId);

        Assert.False(await IsGuestAsync(h, both));
        Assert.True(await IsGuestAsync(h, guest));
        await SaveAsync(h, both.Id, w.BoulderId);
        await Assert.ThrowsAsync<GuestReadOnlyException>(() => SaveAsync(h, guest.Id, w.BoulderId));

        await using var db = h.CreateContext();
        await BoulderMemberGuard.EnsureMemberAsync(db, w.BoulderId, admin.Id);
        await BoulderMemberGuard.EnsureMemberAsync(db, w.BoulderId, both.Id);
        foreach (var outsider in new[] { stranger, otherOwner })
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => BoulderMemberGuard.EnsureMemberAsync(db, w.BoulderId, outsider.Id));
            Assert.Equal(BoulderMemberGuard.NotAMember, refused.Message);
        }

        await Assert.ThrowsAsync<GuestReadOnlyException>(() => BoulderMemberGuard.EnsureMemberAsync(db, w.BoulderId, guest.Id));
    }

    private static Web.Controllers.WallCaller Of(WallStandings standings, Wall wall, User user) => standings.OfAsync(wall, user.Id).GetAwaiter().GetResult();

    private static (bool Admin, bool EditsHolds, bool Guest) Flags(Web.Controllers.WallCaller caller) => (caller.IsAdmin, caller.CanEditHolds, caller.IsGuest);

    private static async Task<Wall> WallAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.Walls.IgnoreQueryFilters().AsNoTracking().Include(x => x.Members).SingleAsync(x => x.Id == h.WallId);
    }

    private static async Task<bool> IsGuestAsync(WallTestHarness h, User user)
    {
        await using var db = h.CreateContext();
        return await GuestAccess.IsGuestAsync(db, h.WallId, user.Id);
    }

    // A tick, as the person: the write guard refuses it to a guest of the boulder's wall.
    private static async Task SaveAsync(WallTestHarness h, Guid userId, Guid boulderId)
    {
        await using var db = h.CreateContext();
        db.CurrentUserId = userId;
        db.Attempts.Add(new Attempt { BoulderId = boulderId, UserId = userId, Type = AttemptType.Attempt });
        await db.SaveChangesAsync();
    }

    private static PublicGuestReader Reader(WallTestHarness h, ICurrentUserService user) =>
        new(new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On), h.RootContextFactory, user, Substitute.For<IKioskContext>());
}
