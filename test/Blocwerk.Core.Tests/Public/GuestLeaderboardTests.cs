// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.Public.PublicWallKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>The leaderboard of a public wall: for visitors only where the owner switched it on, and nobody named who did not agree.</summary>
public sealed class GuestLeaderboardTests
{
    private static readonly DateTimeOffset Yesterday = DateTimeOffset.UtcNow.AddDays(-1);

    [Fact]
    public async Task VisitorsSeeNoLeaderboard_UntilTheOwnerSwitchesItOn_AndNoneAfterItIsOffAgain()
    {
        using var w = await WorldAsync();
        var reader = GuestKit.Reader(w);

        var before = await reader.ReadAsync(w.Harness.WallId);
        await SwitchAsync(w, true);
        Assert.NotEqual(before!.Stamp, await reader.StampAsync(w.Harness.WallId));
        var on = await reader.ReadAsync(w.Harness.WallId);
        await SwitchAsync(w, false);
        Assert.NotEqual(on!.Stamp, await reader.StampAsync(w.Harness.WallId));
        var off = await reader.ReadAsync(w.Harness.WallId);

        Assert.Null(before.Leaderboard);
        Assert.Equal(2, on.Leaderboard!.Count);
        Assert.Null(off!.Leaderboard);
    }

    [Fact]
    public async Task WhoeverDoesNotShare_HasTheNameTheyHaveOnTheRestOfThePage()
    {
        using var w = await WorldAsync();
        await SwitchAsync(w, true);

        var page = await GuestKit.Reader(w).ReadAsync(w.Harness.WallId);
        var html = (await GuestPageRenderTests.RenderAsync<WallDetail>(w, VisitorContentWorld.Nobody(), GuestPageRenderTests.Route(w))).Html;

        var hidden = Assert.Single(page!.Leaderboard!, r => r.Hidden);
        Assert.Equal(hidden.Name, Assert.Single(page.People.Activity, a => a.Person.MadeUp).Person.Name);
        Assert.Equal(w.Sharing.Name, Assert.Single(page.Leaderboard!, r => !r.Hidden).Name);
        Assert.All(page.Leaderboard!, r => Assert.True(r.Score > 0 && r.HardestSendGrade is not null));
        Assert.Contains("leaderboard-table", html, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Hidden.Id.ToString(), html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(w.Hidden.DisplayName, html, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A score that moves would tell a guest who is watching that this person is at the wall right now.</summary>
    [Fact]
    public async Task TodaysClimbs_DoNotCountYet_AndWhoeverSentNothingHasNoRow()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await GradeAsync(w);
        await SwitchAsync(w, true);
        await GuestKit.ClimbAsync(w, w.Hidden, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        await GuestKit.ClimbAsync(w, w.Hidden, Yesterday, DateTimeOffset.UtcNow);

        var today = await GuestKit.Reader(w).ReadAsync(w.Harness.WallId);
        await GuestKit.ClimbAsync(w, w.Hidden, Yesterday, Yesterday);
        var later = await GuestKit.Reader(w).ReadAsync(w.Harness.WallId);

        Assert.Empty(today!.Leaderboard!);
        Assert.Single(later!.Leaderboard!);
    }

    [Fact]
    public async Task OnlyTheOwnerSwitchesIt_OnAPublicWall_WithAnAuditEntry_AndMakingTheWallPrivateSwitchesItOff()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = Service(h);

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => service.ShowLeaderboardAsync(h.WallId, true));
        await service.MakePublicAsync(h.WallId, Confirmed);
        Assert.False((await service.StateAsync(h.WallId)).LeaderboardShown);
        Assert.True(await service.ShowLeaderboardAsync(h.WallId, true));
        Assert.False(await service.ShowLeaderboardAsync(h.WallId, true));
        Assert.True((await service.StateAsync(h.WallId)).LeaderboardShown);

        var owner = h.ActingUser;
        h.ActingUser = await h.AddMemberAsync("admin@test", WallRole.Admin);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(h).ShowLeaderboardAsync(h.WallId, false));
        h.ActingUser = owner;

        await service.MakePrivateAsync(h.WallId);
        await service.MakePublicAsync(h.WallId, Confirmed);

        Assert.Equal(PublicWallService.LeaderboardRefusal, refused.Message);
        Assert.False((await service.StateAsync(h.WallId)).LeaderboardShown);
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.ActivityLog.CountAsync(a => a.Type == ActivityType.VisitorLeaderboardShown && a.UserId == h.Owner.Id));
    }

    [Fact]
    public async Task OnAGymsWall_TheSettingHasNoEffect()
    {
        using var w = await WorldAsync();
        await SwitchAsync(w, true);
        await using (var db = w.Harness.CreateContext())
        {
            var gym = new Gym { Name = "Hall", Address = "Street 1", OwnerId = w.Harness.Owner.Id };
            db.Add(gym);
            await db.SaveChangesAsync();
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.Harness.WallId).ExecuteUpdateAsync(s => s.SetProperty(x => x.GymId, gym.Id));
        }

        Assert.Null((await GuestKit.Reader(w).ReadAsync(w.Harness.WallId))!.Leaderboard);
    }

    // One member who shares and one who does not, each with a climb from yesterday.
    private static async Task<VisitorContentWorld> WorldAsync()
    {
        var w = await VisitorContentWorld.CreateAsync();
        await GradeAsync(w);
        await GuestKit.ClimbAsync(w, w.Hidden, Yesterday, Yesterday);
        await GuestKit.ClimbAsync(w, w.Sharing, Yesterday, Yesterday);
        return w;
    }

    private static async Task GradeAsync(VisitorContentWorld w)
    {
        await using var db = w.Harness.CreateContext();
        await db.Boulders.Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, "6B"));
    }

    private static async Task SwitchAsync(VisitorContentWorld w, bool shown) =>
        Assert.True(await Service(w.Harness).ShowLeaderboardAsync(w.Harness.WallId, shown));
}
