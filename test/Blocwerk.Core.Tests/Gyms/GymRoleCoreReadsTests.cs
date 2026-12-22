// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Moderation;
using Blocwerk.Core.Visits;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// The reads that decided by the member row alone also know the role somebody holds through the wall's gym: inviting,
/// being reported, showing a clip to visitors, running a 3D runner, watching jobs. Each for the gym's own people only.
/// </summary>
public sealed class GymRoleCoreReadsTests
{
    [Fact]
    public async Task AGymsMaintainers_InviteToItsWall_AndTheirLinkEndsWithTheirRole()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var guestWhoModerates = await h.AddMemberAsync("guest-mod@test", WallRole.Guest);
        var p = await PeopleAsync(h, (guestWhoModerates, GymRole.Moderator));
        var visits = VisitFixture.Service(h, new VisitTestClock(VisitFixture.Start));

        foreach (var maintainer in new[] { p.Admin, p.Moderator, guestWhoModerates })
        {
            h.ActingUser = maintainer;
            Assert.True(await visits.CallerIsMemberAsync(h.WallId));
            Assert.False(string.IsNullOrEmpty(await h.WallService.GetOrCreateJoinTokenAsync(h.WallId)));
            var link = await visits.CreateAsync(h.WallId);
            Assert.Equal(VisitLinkStatus.Open, (await visits.LookUpAsync(link.Token)).Status);

            await using var db = h.CreateContext();
            await db.GymMembers.Where(m => m.GymId == p.GymId && m.UserId == maintainer.Id).ExecuteDeleteAsync();
            Assert.Equal(VisitLinkStatus.NotFound, (await visits.LookUpAsync(link.Token)).Status);
        }

        foreach (var outsider in new[] { p.Stranger, p.OtherAdmin })
        {
            h.ActingUser = outsider;
            Assert.False(await visits.CallerIsMemberAsync(h.WallId));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.WallService.GetOrCreateJoinTokenAsync(h.WallId));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => visits.CreateAsync(h.WallId));
        }
    }

    [Fact]
    public async Task AGymsMaintainer_CanBeReportedOnItsWall_AStrangerIsNotFound()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var p = await PeopleAsync(h);
        h.ActingUser = s.Member;

        var report = await ModerationScenario.Reports(h).FileAsync(new(ReportTargetKind.Person, p.Moderator.Id, h.WallId, ReportReason.Other, null));

        Assert.Equal(p.Moderator.Id, report.TargetId);
        foreach (var outsider in new[] { p.Stranger, p.OtherAdmin })
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => ModerationScenario.Reports(h).FileAsync(new(ReportTargetKind.Person, outsider.Id, h.WallId, ReportReason.Other, null)));
        }
    }

    [Fact]
    public async Task AVisitorWatchesAMaintainersClip_OnlyWhenTheyShareTheirInfo_AndNotASharingOutsiders()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var p = await PeopleAsync(w.Harness);
        await w.SetSharingAsync(p.Admin.Id, true);
        await w.SetSharingAsync(p.OtherAdmin.Id, true);
        var (shared, unshared, foreign) = (await w.VideoAsync(p.Admin), await w.VideoAsync(p.Moderator), await w.VideoAsync(p.OtherAdmin));

        Assert.NotNull(await w.VideosForNobody().GetVideoFileAsync(shared));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => w.VideosForNobody().GetVideoFileAsync(unshared));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => w.VideosForNobody().GetVideoFileAsync(foreign));
    }

    [Fact]
    public async Task AGymsAdmin_LetsTheirRunnerServeItsWall_ItsModeratorAndAnotherGymsAdminDoNot()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var p = await PeopleAsync(h);
        var runners = new GpuRunnerService(h.DbContextFactory, h.CurrentUser, f.Queue, f.NewRecognitionQueue(), NullLogger<GpuRunnerService>.Instance, null);
        var (shared, _) = await f.AddRunnerAsync("shared", shared: true);

        foreach (var (person, administers) in new[] { (p.Admin, true), (p.Moderator, false), (p.OtherAdmin, false), (p.Stranger, false) })
        {
            h.ActingUser = person;
            var (own, _) = await f.AddRunnerAsync(person.DisplayName, ownerId: person.Id, walls: h.WallId);
            Assert.Equal(administers, (await runners.GetWallChoicesAsync(own.Id)).Any(c => c.WallId == h.WallId));

            await using var db = h.CreateContext();
            Assert.Equal(administers, await f.Queue.Assignments(db).AnyAsync(a => a.RunnerId == own.Id));

            db.GpuRunnerApprovals.Add(new GpuRunnerApproval { WallId = h.WallId, RunnerId = shared.Id, ApprovedByUserId = person.Id });
            await db.SaveChangesAsync();
            Assert.Equal(administers, await f.Queue.Approvals(db).AnyAsync(a => a.RunnerId == shared.Id));
            await db.GpuRunnerApprovals.ExecuteDeleteAsync();
            db.ChangeTracker.Clear();
        }
    }

    [Fact]
    public async Task AGymsAdmin_WatchesItsWallsJobs_ItsModeratorAndAnotherGymsAdminDoNot()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var p = await PeopleAsync(h);
        var jobs = new JobProgressService(h.DbContextFactory, h.CurrentUser, new JobProgressReader(h.RootContextFactory));

        foreach (var (person, administers) in new[] { (p.Admin, true), (p.Moderator, false), (p.OtherAdmin, false), (p.Stranger, false) })
        {
            h.ActingUser = person;
            Assert.Equal(administers, await jobs.CanWatchAsync(h.WallId, default));
        }

        // Out of the gym, the wall is a home wall again and the role gives nothing on it.
        await GymKit.PutWallIntoAsync(h, null);
        h.ActingUser = p.Admin;
        Assert.False(await jobs.CanWatchAsync(h.WallId, default));
    }

    [Fact]
    public async Task AGymsAdmins_AreToldWhatItsWallsAdminsAre_ItsModeratorAndAnotherGymsAdminAreNot()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var p = await PeopleAsync(h);
        await using var db = h.CreateContext();

        var told = await PushNotificationService.WallAdminIdsAsync(db, h.WallId);

        Assert.Contains(p.Admin.Id, told);
        Assert.DoesNotContain(p.Moderator.Id, told);
        Assert.DoesNotContain(p.OtherAdmin.Id, told);
        await GymKit.PutWallIntoAsync(h, null);
        Assert.Equal([h.Owner.Id], await PushNotificationService.WallAdminIdsAsync(db, h.WallId));
    }

    [Fact]
    public async Task AMemberAndAGymsMaintainer_ShareItsWall_ForTheProfileAndForABlock_OutsidersDoNot()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var p = await PeopleAsync(h);
        h.ActingUser = member;
        var blocks = new UserBlockService(h.DbContextFactory, h.CurrentUser, ModerationScenario.Reports(h), NullLogger<UserBlockService>.Instance);

        foreach (var (person, shares) in new[] { (p.Admin, true), (p.Moderator, true), (p.OtherAdmin, false), (p.Stranger, false) })
        {
            Assert.Equal(shares, await h.WallService.UsersShareAWallAsync(member.Id, person.Id));
            Assert.Equal(shares, await h.WallService.UsersShareAWallAsync(person.Id, member.Id));
            if (shares)
            {
                Assert.Equal(person.Id, (await blocks.BlockAsync(person.Id)).UserId);
            }
            else
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => blocks.BlockAsync(person.Id));
            }
        }

        Assert.True(await h.WallService.UsersShareAWallAsync(p.Admin.Id, p.Moderator.Id));
        await GymKit.PutWallIntoAsync(h, null);
        Assert.False(await h.WallService.UsersShareAWallAsync(member.Id, p.Admin.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => blocks.BlockAsync(p.Admin.Id));
    }

    // The harness's wall in a gym with an admin and a moderator, neither with a member row; another gym's admin; a stranger.
    private static async Task<People> PeopleAsync(WallTestHarness h, params (User User, GymRole Role)[] more)
    {
        var (admin, moderator, stranger) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", [(admin, GymRole.Admin), (moderator, GymRole.Moderator), .. more]);
        var (_, otherAdmin) = await GymKit.GymAsync(h, "Other");
        await GymKit.PutWallIntoAsync(h, gymId);
        return new People(gymId, admin, moderator, stranger, otherAdmin);
    }

    private sealed record People(Guid GymId, User Admin, User Moderator, User Stranger, User OtherAdmin);
}
