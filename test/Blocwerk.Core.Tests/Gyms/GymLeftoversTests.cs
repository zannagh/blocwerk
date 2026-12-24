// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The hourly sweep of gyms: run-out invitations go, and suggestions taken back once they no longer count.</summary>
public class GymLeftoversTests
{
    [Fact]
    public async Task TheSweep_DeletesWhatRanOutOrWasTakenBack_AndNothingElse()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var now = DateTimeOffset.UtcNow;
        var gym = new Gym { Name = "Blockhaus", Address = "Freiburg", OwnerId = sam.Id };
        await using (var db = h.CreateContext())
        {
            db.Gyms.Add(gym);
            db.GymInvitations.AddRange(Invitation("run out", now.AddMinutes(-1)), Invitation("open", now.AddDays(1)));
            db.GymRequests.AddRange(
                Request("taken back", GymRequestStatus.Withdrawn, now.AddHours(-25)),
                Request("still counts", GymRequestStatus.Withdrawn, now.AddHours(-23)),
                Request("waiting", GymRequestStatus.Pending, now.AddDays(-9)),
                Request("declined", GymRequestStatus.Declined, now.AddDays(-9)));
            await db.SaveChangesAsync();
        }

        await using var services = new ServiceCollection()
            .AddSingleton<IDbContextFactory<BlocwerkDbContext>>(h.DbContextFactory).BuildServiceProvider();
        Assert.Equal(2, await UploadHousekeepingWorker.SweepGymsAsync(services, now, default));

        await using var after = h.CreateContext();
        Assert.Equal("open", Assert.Single(await after.GymInvitations.IgnoreQueryFilters().ToListAsync()).TokenHash);
        Assert.Equal(
            ["declined", "still counts", "waiting"],
            await after.GymRequests.IgnoreQueryFilters().Select(r => r.Name).OrderBy(n => n).ToListAsync());

        GymInvitation Invitation(string hash, DateTimeOffset expires) =>
            new() { GymId = gym.Id, Role = GymRole.Admin, TokenHash = hash, InvitedById = sam.Id, ExpiresAt = expires };

        GymRequest Request(string name, GymRequestStatus status, DateTimeOffset made) =>
            new() { UserId = sam.Id, Name = name, Address = "Freiburg", Reason = "why", Status = status, CreatedAt = made };
    }
}
