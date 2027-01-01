// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>What the Request Access tests share: a service for one acting person, strangers, extra walls and the stored rows.</summary>
internal static class AccessRequestKit
{
    /// <summary>The time the tests start at.</summary>
    public static readonly DateTimeOffset Start = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The service as <paramref name="who"/> (nobody when null: the caller is not signed in).</summary>
    public static WallAccessRequestService ServiceAs(
        WallTestHarness h, User? who, MovableClock? clock = null, IPushNotificationService? push = null, PublicWallsSwitch? publicWalls = null,
        IKioskContext? kiosk = null, ILogger<WallAccessRequestService>? logger = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        if (who is null)
        {
            current.GetCurrentUserAsync().Returns<User>(_ => throw new UnauthorizedAccessException("Not signed in"));
        }
        else
        {
            current.GetCurrentUserAsync().Returns(who);
        }

        return new WallAccessRequestService(
            h.DbContextFactory, current, publicWalls ?? PublicWallsSwitch.On, push, logger ?? NullLogger<WallAccessRequestService>.Instance, kiosk, clock ?? new MovableClock(Start));
    }

    /// <summary>A signed-in account that is on no wall; it agreed to the rules, as a harness user does.</summary>
    public static async Task<User> StrangerAsync(WallTestHarness h, string name, bool sharesInfo = false)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = name + "@test", DisplayName = name, TermsAcceptedAt = DateTimeOffset.UtcNow, SharesInfoOnPublicWalls = sharesInfo, Email = name + "@secret.example" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    /// <summary>A second wall of the harness's owner, flagged public.</summary>
    public static async Task<Guid> PublicWallAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var wall = new Wall { Name = "Other Wall", OwnerId = h.Owner.Id, Photo = [1], PhotoContentType = "image/jpeg" };
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = h.Owner.Id, Role = WallRole.Admin });
        await db.SaveChangesAsync();
        await PublicReadKit.FlagAsync(h, wall.Id, true);
        return wall.Id;
    }

    public static async Task<List<WallAccessRequest>> RowsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.WallAccessRequests.AsNoTracking().OrderBy(r => r.CreatedAt).ToListAsync();
    }

    public static async Task<Guid> PendingIdAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        return await db.WallAccessRequests.Where(r => r.UserId == userId && r.Status == AccessRequestStatus.Pending).Select(r => r.Id).SingleAsync();
    }

    public static async Task<WallRole?> RoleAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        return await db.WallMembers.Where(m => m.WallId == h.WallId && m.UserId == userId).Select(m => (WallRole?)m.Role).SingleOrDefaultAsync();
    }

    /// <summary>The harness with one public wall.</summary>
    public static async Task<WallTestHarness> WallAsync()
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        return h;
    }

    /// <summary>Somebody who asked the wall and was declined and blocked.</summary>
    public static async Task<User> BlockedAsync(WallTestHarness h, string name, bool sharesInfo = false, MovableClock? clock = null)
    {
        var user = await StrangerAsync(h, name, sharesInfo);
        await ServiceAs(h, user, clock).RequestAsync(h.WallId, null, "Typed");
        await ServiceAs(h, h.Owner, clock).DecideAsync(h.WallId, await PendingIdAsync(h, user.Id), AccessRequestAction.DeclineAndBlock);
        return user;
    }
}
