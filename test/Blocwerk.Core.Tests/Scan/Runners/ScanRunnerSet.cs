// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>The runners of a scan claim case, all able to process scans.</summary>
internal static class ScanRunnerSet
{
    /// <summary>
    /// The runners of a case: the wall's own (in <paramref name="own"/>'s state, or none), the installation's, a runner a
    /// non-admin shared and the wall approved, and another user's private runner of their own wall. All may process scans.
    /// </summary>
    public static async Task<Dictionary<string, GpuRunner>> CreateAsync(RunnerFixture f, string own)
    {
        var h = f.Harness;
        var admin = await UserAsync(h, "site-admin", IdentityRole.Admin);
        var friend = await UserAsync(h, "friend", IdentityRole.User);
        var runners = new Dictionary<string, GpuRunner>
        {
            ["installation"] = (await f.AddRunnerAsync("pc", shared: true, ownerId: admin.Id)).Runner,
            ["friend"] = (await f.AddRunnerAsync("friend", shared: true, ownerId: friend.Id)).Runner,
            ["private"] = (await f.AddRunnerAsync("private", ownerId: friend.Id, walls: await WallOfAsync(h, friend))).Runner,
        };
        await f.ApproveAsync(h.WallId, runners["friend"]);
        if (own != "none")
        {
            runners["own"] = (await f.AddRunnerAsync("own", online: own != "offline", walls: h.WallId)).Runner;
        }

        foreach (var runner in runners.Values)
        {
            await ScanJobSeed.CanProcessScansAsync(h, runner);
        }

        if (own == "paused")
        {
            await using var db = h.CreateContext();
            await db.GpuRunners.Where(r => r.Id == runners["own"].Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Paused, true));
        }

        if (own == "busy")
        {
            var splat = await f.AddJobAsync(h.WallId);
            Assert.Equal(splat.Id, (await f.Queue.TryClaimAsync(runners["own"], null, CancellationToken.None))?.Id);
        }

        return runners;
    }

    public static async Task<User> UserAsync(WallTestHarness h, string name, IdentityRole role)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = $"{name}-{Guid.NewGuid():N}", DisplayName = name, Role = role };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<Guid> WallOfAsync(WallTestHarness h, User owner)
    {
        await using var db = h.CreateContext();
        var wall = new Wall { Name = $"{owner.DisplayName}'s wall", OwnerId = owner.Id };
        db.Walls.Add(wall);
        await db.SaveChangesAsync();
        return wall.Id;
    }
}
