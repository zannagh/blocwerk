// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What the gym tests share: a service for one acting person, accounts, a stored gym and a wall put into it.</summary>
internal static class GymKit
{
    public static readonly GymDraft Draft = new("Blockhaus", GymKind.Gym, "Musterstr. 1, Freiburg", null, null, null);

    /// <summary>The service as <paramref name="who"/> (nobody when null: the caller is not signed in).</summary>
    public static GymService ServiceAs(
        WallTestHarness h, User? who, PublicWallsSwitch? publicWalls = null, IKioskContext? kiosk = null, DataDocumentStore? documents = null,
        GymCreationOptions? limits = null, IPushNotificationService? push = null)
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

        return new GymService(h.DbContextFactory, current, publicWalls ?? PublicWallsSwitch.On, documents ?? new DataDocumentStore(), NullLogger<GymService>.Instance, kiosk, limits, push);
    }

    /// <summary>The service over a given current-user service: the real one refuses a suspended account itself.</summary>
    public static GymService ServiceWith(WallTestHarness h, ICurrentUserService current, PublicWallsSwitch publicWalls) =>
        new(h.DbContextFactory, current, publicWalls, new DataDocumentStore(), NullLogger<GymService>.Instance);

    /// <summary>Logging by grade as <paramref name="who"/>.</summary>
    public static GymAscentService AscentsAs(WallTestHarness h, User who, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymAscentService(h.DbContextFactory, current, NullLogger<GymAscentService>.Instance, kiosk);
    }

    /// <summary>Gives <paramref name="who"/> a role the way it is given: <paramref name="admin"/> invites and they accept.</summary>
    public static async Task JoinAsync(WallTestHarness h, User admin, Guid gymId, User who, GymRole role) =>
        await ServiceAs(h, who).AcceptInvitationAsync((await ServiceAs(h, admin).InviteAsync(gymId, role)).Token);

    /// <summary>Asking for a gym, and deciding about it, as <paramref name="who"/>.</summary>
    public static GymRequestService RequestsAs(WallTestHarness h, User who, IPushNotificationService? push = null, IEmailSender? mail = null, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymRequestService(h.DbContextFactory, current, new Blocwerk.Core.Configuration.BlocwerkSettings(), NullLogger<GymRequestService>.Instance, push, mail, kiosk);
    }

    /// <summary>Finding and handing over gyms as <paramref name="who"/>.</summary>
    public static GymHandOverService HandOversAs(WallTestHarness h, User who, IPushNotificationService? push = null, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymHandOverService(h.DbContextFactory, current, ServiceAs(h, who, kiosk: kiosk), push, kiosk);
    }

    /// <summary>Sessions as <paramref name="who"/> (nobody when null: the caller is not signed in), on the given clock or the real one.</summary>
    public static Services.SessionService SessionsAs(WallTestHarness h, User? who, TimeProvider? clock = null)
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

        return new Services.SessionService(h.DbContextFactory, current, NullLogger<Services.SessionService>.Instance, clock: clock);
    }

    /// <summary>Deletes the gym, as an app admin does: its climbs stay with their people, without a gym.</summary>
    public static async Task DeleteAsync(WallTestHarness h, Guid gymId)
    {
        await using var db = h.CreateContext();
        db.Gyms.Remove(await db.Gyms.SingleAsync(g => g.Id == gymId));
        await db.SaveChangesAsync();
    }

    /// <summary>Hides the gym, as an app admin does.</summary>
    public static async Task HideAsync(WallTestHarness h, Guid gymId)
    {
        await using var db = h.CreateContext();
        await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsHidden, true));
    }

    /// <summary>A signed-in account on no wall and in no gym, which agreed to the rules; an app admin when asked.</summary>
    public static async Task<User> AccountAsync(WallTestHarness h, string name, bool appAdmin = false, bool suspended = false)
    {
        await using var db = h.CreateContext();
        var user = new User
        {
            Identifier = name + "@test", DisplayName = name, TermsAcceptedAt = DateTimeOffset.UtcNow,
            Role = appAdmin ? IdentityRole.Admin : IdentityRole.User, SuspendedAt = suspended ? DateTimeOffset.UtcNow : null,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    /// <summary>A gym owned by a new account, with the people given their roles. Returns the gym and its owner.</summary>
    public static async Task<(Guid GymId, User Owner)> GymAsync(WallTestHarness h, string name = "Blockhaus", params (User User, GymRole Role)[] members)
    {
        var owner = await AccountAsync(h, "owner-of-" + name);
        await using var db = h.CreateContext();
        var gym = new Gym { Name = name, Address = "Musterstr. 1, Freiburg", OwnerId = owner.Id };
        db.Gyms.Add(gym);
        db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = owner.Id, Role = GymRole.Admin });
        db.GymMembers.AddRange(members.Select(m => new GymMember { GymId = gym.Id, UserId = m.User.Id, Role = m.Role }));
        await db.SaveChangesAsync();
        return (gym.Id, owner);
    }

    /// <summary>Puts the harness's wall into the gym (creating a wall inside a gym comes with the web pages).</summary>
    public static async Task PutWallIntoAsync(WallTestHarness h, Guid? gymId)
    {
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(x => x.Id == h.WallId).ExecuteUpdateAsync(s => s.SetProperty(x => x.GymId, gymId));
    }

    public static async Task<List<(Guid UserId, GymRole Role)>> RolesAsync(WallTestHarness h, Guid gymId)
    {
        await using var db = h.CreateContext();
        return (await db.GymMembers.Where(m => m.GymId == gymId).OrderBy(m => m.CreatedAt).ToListAsync()).Select(m => (m.UserId, m.Role)).ToList();
    }
}
