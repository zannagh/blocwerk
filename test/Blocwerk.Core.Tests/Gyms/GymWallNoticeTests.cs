// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The one-time notice about public walls, for somebody whose wall is public through its gym.</summary>
public sealed class GymWallNoticeTests
{
    [Fact]
    public async Task SomebodyWhoClosedTheNotice_IsToldAgain_WhenTheyAddAWallToAGym()
    {
        await using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (w.Hidden, GymRole.Admin));
        await NoticeKit.ToldAsync(w, w.Hidden, DateTimeOffset.UtcNow.AddMinutes(-1));
        var service = NoticeKit.Service(w, w.Hidden);
        Assert.Null(await service.CurrentAsync());

        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(w.Hidden);
        var walls = new WallService(
            h.DbContextFactory, current, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, publicWalls: PublicWallsSwitch.On);
        var wall = await walls.CreateFromFormAsync(
            Guid.NewGuid(), "Spray", null, 30, null, null, false, default, new GymWallPlacement(gymId, new PublicWallChecklist(true, true, true)));

        Assert.Equal(["Spray"], (await service.CurrentAsync())!.Walls);
        await using var db = h.CreateContext();

        // The wall's own entry tells them, not only that they joined it just now.
        await db.WallMembers.IgnoreQueryFilters().Where(m => m.WallId == wall.Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.JoinedAt, DateTimeOffset.UtcNow.AddDays(-2)));
        Assert.Equal(["Spray"], (await service.CurrentAsync())!.Walls);
    }
}
