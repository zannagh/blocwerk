// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A past session on a home wall: only one the caller is a member of, and it is a place of its own.</summary>
public sealed class PastLoggingWallTests
{
    [Fact]
    public async Task OnAWallOfTheCaller_ItIsOpened_WithTheWall()
    {
        using var w = await SessionHistoryWorld.CreateAsync();

        var opened = await w.Sessions.OpenPastSessionAsync(null, w.Harness.WallId, PastLoggingKit.Morning, 60);

        Assert.Equal((w.Harness.WallId, (Guid?)null), (opened.WallId!.Value, opened.GymId));
        Assert.Equal(w.Harness.WallId, (await w.SessionAsync(opened.Id)).WallId);
    }

    [Fact]
    public async Task OnAWallOfSomebodyElse_ItIsRefused()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var stranger = await GymKit.AccountAsync(w.Harness, "stranger");
        Guid foreign;
        await using (var db = w.Harness.CreateContext())
        {
            db.CurrentUserId = Guid.Empty;
            var wall = new Wall { Name = "Not mine", OwnerId = stranger.Id, Photo = [1, 2, 3], PhotoContentType = "image/jpeg" };
            db.Walls.Add(wall);
            db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = stranger.Id, Role = WallRole.Admin });
            await db.SaveChangesAsync();
            foreign = wall.Id;
        }

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => w.Sessions.OpenPastSessionAsync(null, foreign, PastLoggingKit.Morning, 60));

        Assert.Equal(SessionService.PastWallMessage, refused.Message);
        Assert.Empty(await PastLoggingKit.SessionsAsync(w.Harness));
    }

    [Fact]
    public async Task BothAWallAndAGym_IsRefused()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);

        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => w.Sessions.OpenPastSessionAsync(gymId, w.Harness.WallId, PastLoggingKit.Morning, 60));

        Assert.Equal(SessionService.OnePlaceMessage, refused.Message);
    }
}
