// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// Which runners the notice counts: the same ones the claim does (<see cref="ScanRunnerRule"/>). A revoked runner, or one
/// whose owner is suspended, locked out or deleted, does not; a wall's approval of a shared runner changes nothing, since
/// the installation's runner needs none and a user's shared runner never gets a scan.
/// </summary>
public class ScanRunnerEligibilityNoticeTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task ARunnerThatIsRevoked_DoesNotCount()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("own", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        Assert.Equal(ScanRunnerState.Online, (await AskAsync(f)).State);

        await using (var db = h.CreateContext())
        {
            await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, f.Clock.GetUtcNow()));
        }

        Assert.Equal((ScanRunnerState.None, ScanRunnerNoneReason.NoRunner), ((await AskAsync(f)).State, (await AskAsync(f)).Reason));
    }

    [Theory]
    [InlineData("suspended")]
    [InlineData("locked")]
    [InlineData("deleted")]
    public async Task AnInstallationRunner_WhoseOwnerIsSuspendedLockedOrDeleted_DoesNotCount(string account)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var admin = await ScanRunnerSet.UserAsync(h, "site-admin", IdentityRole.Admin);
        var (runner, _) = await f.AddRunnerAsync("pc", shared: true, ownerId: admin.Id);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        Assert.Equal(ScanRunnerState.Online, (await AskAsync(f)).State);

        var now = f.Clock.GetUtcNow();
        await using (var db = h.CreateContext())
        {
            var user = await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == admin.Id);
            switch (account)
            {
                case "suspended":
                    user.SuspendedAt = now;
                    break;
                case "locked":
                    user.LockoutUntil = now.AddHours(1);
                    break;
                default:
                    user.DeletedAt = now;
                    break;
            }

            await db.SaveChangesAsync();
        }

        Assert.Equal(ScanRunnerNoneReason.NoRunner, (await AskAsync(f)).Reason);
    }

    [Theory]
    [InlineData(true, false, ScanRunnerState.Online)]
    [InlineData(true, true, ScanRunnerState.Online)]
    [InlineData(false, false, ScanRunnerState.None)]
    [InlineData(false, true, ScanRunnerState.None)]
    public async Task ASharedRunner_CountsByItsOwnersRole_NotByTheWallsApproval(bool ownerIsSiteAdmin, bool approved, ScanRunnerState expected)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var owner = await ScanRunnerSet.UserAsync(h, "owner", ownerIsSiteAdmin ? IdentityRole.Admin : IdentityRole.User);
        var (runner, _) = await f.AddRunnerAsync("shared", shared: true, ownerId: owner.Id);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        if (approved)
        {
            await f.ApproveAsync(h.WallId, runner);
        }

        Assert.Equal(expected, (await AskAsync(f)).State);
    }

    private static async Task<ScanRunnerAvailability> AskAsync(RunnerFixture f)
    {
        await using var db = f.Harness.CreateContext();
        return await f.Queue.ScanRunnerAvailabilityAsync(db, f.Harness.WallId, false, None);
    }
}
