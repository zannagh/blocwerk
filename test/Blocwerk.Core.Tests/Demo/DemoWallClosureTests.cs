// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Blocwerk.Core.Visits;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// Nobody gets into the demo wall: no invite is made, rotated or redeemed, no visitor link, no kiosk or wall key and no 3D runner,
/// even for the wall's own admin. The same calls still work on an ordinary wall.
/// </summary>
public sealed class DemoWallClosureTests
{
    [Fact]
    public async Task TheInviteLink_IsNeitherMadeNorReplaced()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await MarkDemoAsync(h);

        var made = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.WallService.GetOrCreateJoinTokenAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.WallService.RotateJoinTokenAsync(h.WallId));

        Assert.Equal(DemoWallGuard.Refusal, made.Message);
        await using var db = h.CreateContext();
        Assert.Null(await db.Walls.Where(w => w.Id == h.WallId).Select(w => w.JoinToken).SingleAsync());
    }

    [Fact]
    public async Task AnInviteMadeBefore_JoinsNobody_AndIsNotPreviewed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var invite = await h.WallService.GetOrCreateJoinTokenAsync(h.WallId);
        var climber = await NonMemberAsync(h);
        await MarkDemoAsync(h);
        h.ActingUser = climber;

        await Assert.ThrowsAsync<UserFacingException>(() => h.WallService.JoinWallAsync(invite));

        Assert.Null(await h.WallService.GetWallByJoinTokenAsync(invite));
        await using var db = h.CreateContext();
        Assert.False(await db.WallMembers.AnyAsync(m => m.UserId == climber.Id));
    }

    [Fact]
    public async Task NoVisitorLink_IsMade()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await MarkDemoAsync(h);
        var visits = new WallVisitService(h.DbContextFactory, h.CurrentUser, NullLogger<WallVisitService>.Instance);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => visits.CreateAsync(h.WallId));

        await using var db = h.CreateContext();
        Assert.False(await db.WallVisitLinks.AnyAsync());
    }

    [Fact]
    public async Task NoKioskKey_IsMade_ButAnOrdinaryWallStillGetsOne()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var (ordinary, _) = await h.ApiKeyService.CreateKioskKeyAsync(h.WallId, h.Owner.Id, "before", expiresAt: null);
        await MarkDemoAsync(h);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => h.ApiKeyService.CreateKioskKeyAsync(h.WallId, h.Owner.Id, "tablet", expiresAt: null));

        Assert.NotEqual(Guid.Empty, ordinary.Id);
    }

    [Fact]
    public async Task NoWallKey_IsMade()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await MarkDemoAsync(h);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => h.ApiKeyService.CreateWallKeyAsync(h.WallId, h.Owner.Id, "script", expiresAt: null, allowWrite: true));
    }

    [Fact]
    public async Task NoRunner_IsMadeFor_ServesOrIsApprovedFor_TheDemoWall()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var service = new GpuRunnerService(h.DbContextFactory, h.CurrentUser, f.Queue, f.NewRecognitionQueue(), NullLogger<GpuRunnerService>.Instance);
        var created = await service.CreateAsync(h.WallId, "gpu");
        await using (var db = h.CreateContext())
        {
            await db.GpuRunnerWalls.ExecuteDeleteAsync();
            await db.GpuRunners.ExecuteUpdateAsync(x => x.SetProperty(r => r.SharedWithOtherWalls, true));
        }

        await MarkDemoAsync(h);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateAsync(h.WallId, "another"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SetServesWallAsync(created.Runner.Id, h.WallId, serves: true));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SetRunnerApprovalAsync(h.WallId, created.Runner.Id, approve: true));
        await service.SetServesWallAsync(created.Runner.Id, h.WallId, serves: false);
        await using var check = h.CreateContext();
        Assert.False(await check.GpuRunnerWalls.AnyAsync());
        Assert.False(await check.GpuRunnerApprovals.AnyAsync());
    }

    [Fact]
    public async Task ANewRunner_ServesTheOwnersOtherWalls_ButNotADemoWallTheyOwn()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var other = new Entities.Wall { Name = "Second", OwnerId = h.Owner.Id };
        var demo = new Entities.Wall { Name = "Demo", OwnerId = h.Owner.Id, IsDemo = true };
        await using (var db = h.CreateContext())
        {
            db.Walls.AddRange(other, demo);
            await db.SaveChangesAsync();
        }

        var service = new GpuRunnerService(h.DbContextFactory, h.CurrentUser, f.Queue, f.NewRecognitionQueue(), NullLogger<GpuRunnerService>.Instance);
        await service.CreateAsync(h.WallId, "gpu");

        await using var check = h.CreateContext();
        var served = await check.GpuRunnerWalls.Select(r => r.WallId).ToListAsync();
        Assert.Equal(new[] { h.WallId, other.Id }.Order(), served.Order());
    }

    internal static async Task MarkDemoAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(x => x.SetProperty(w => w.IsDemo, true));
    }

    private static async Task<Entities.User> NonMemberAsync(WallTestHarness h)
    {
        var user = await h.AddMemberAsync("climber", WallRole.Member);
        await using var db = h.CreateContext();
        await db.WallMembers.Where(m => m.UserId == user.Id).ExecuteDeleteAsync();
        return user;
    }
}
