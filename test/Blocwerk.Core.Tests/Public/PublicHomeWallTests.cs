// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Contracts.Feed;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using static Blocwerk.Core.Tests.Public.PublicWallKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>A public wall can be somebody's home without a membership, for as long as it is public.</summary>
public sealed class PublicHomeWallTests
{
    [Fact]
    public async Task APublicWall_CanBeTheHomeOfSomebodyWhoIsNotOnIt()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var visitor = await MeProfileControllerTests.AddUserAsync(h, "visitor@test");
        await Service(h).MakePublicAsync(h.WallId, Confirmed);

        await Account(h, visitor, PublicWallsSwitch.On).SetHomeWallAsync(h.WallId);

        Assert.Equal(h.WallId, await HomeAsync(h, visitor));
    }

    [Fact]
    public async Task APrivateWall_OrOneBehindTheSwitch_IsRefused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var visitor = await MeProfileControllerTests.AddUserAsync(h, "visitor@test");

        await Assert.ThrowsAsync<NotAWallMemberException>(() => Account(h, visitor, PublicWallsSwitch.On).SetHomeWallAsync(h.WallId));
        await Service(h).MakePublicAsync(h.WallId, Confirmed);
        await Assert.ThrowsAsync<NotAWallMemberException>(() => Account(h, visitor, PublicWallsSwitch.Off).SetHomeWallAsync(h.WallId));

        Assert.Null(await HomeAsync(h, visitor));
    }

    [Fact]
    public async Task MadePrivate_TheWallIsNoLongerAVisitorsHome_AndStaysAMembers()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var visitor = await MeProfileControllerTests.AddUserAsync(h, "visitor@test");
        await Service(h).MakePublicAsync(h.WallId, Confirmed);
        await Account(h, member, PublicWallsSwitch.On).SetHomeWallAsync(h.WallId);
        await Account(h, visitor, PublicWallsSwitch.On).SetHomeWallAsync(h.WallId);

        await Service(h).MakePrivateAsync(h.WallId);

        Assert.Null(await HomeAsync(h, visitor));
        Assert.Equal(h.WallId, await HomeAsync(h, member));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithItsGymClosed_TheWallIsNoLongerAVisitorsHome_AndStaysAMembers(bool delete)
    {
        using var h = new WallTestHarness();
        var (gymId, _) = await GymWallAsync(h);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var visitor = await MeProfileControllerTests.AddUserAsync(h, "visitor@test");
        await Account(h, member, PublicWallsSwitch.On).SetHomeWallAsync(h.WallId);
        await Account(h, visitor, PublicWallsSwitch.On).SetHomeWallAsync(h.WallId);
        var root = GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true));
        var before = (await ToldAsync(h)).Count;

        if (delete)
        {
            await GymKit.HideAsync(h, gymId);
        }

        await (delete ? root.DeleteAsync(gymId, "Blockhaus") : root.SetHiddenAsync(gymId, true));

        Assert.Null(await HomeAsync(h, visitor));
        Assert.Equal(h.WallId, await HomeAsync(h, member));

        // The visitor's own devices hear of it, nobody else's.
        Assert.Equal([visitor.Id], (await ToldAsync(h)).Skip(before));
    }

    [Fact]
    public async Task WithItsGymHidden_AWallThatIsPublicByItself_StaysAVisitorsHome()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Service(h).MakePublicAsync(h.WallId, Confirmed);
        var (gymId, _) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);
        var visitor = await MeProfileControllerTests.AddUserAsync(h, "visitor@test");
        await Account(h, visitor, PublicWallsSwitch.On).SetHomeWallAsync(h.WallId);

        await GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true)).SetHiddenAsync(gymId, true);

        Assert.Equal(h.WallId, await HomeAsync(h, visitor));
    }

    [Fact]
    public async Task AGymsMaintainer_MayHaveItsWallAsHome_WhilePublicWallsAreOff_AndKeepsItWhenTheGymIsHidden()
    {
        using var h = new WallTestHarness();
        var (gymId, moderator) = await GymWallAsync(h);

        await Account(h, moderator, PublicWallsSwitch.Off).SetHomeWallAsync(h.WallId);
        await GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true)).SetHiddenAsync(gymId, true);

        Assert.Equal(h.WallId, await HomeAsync(h, moderator));
    }

    // Whose own devices were told of a profile change, in order.
    private static async Task<List<Guid?>> ToldAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return (await db.WallChanges.Where(c => c.Kind == FeedKinds.UserProfile && c.Audience == FeedAudience.User).ToListAsync())
            .OrderBy(c => c.Seq).Select(c => c.AudienceUserId).ToList();
    }

    // The harness wall in a gym with one moderator, who has no row on the wall itself.
    private static async Task<(Guid GymId, User Moderator)> GymWallAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        var moderator = await GymKit.AccountAsync(h, "mod");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        await GymKit.PutWallIntoAsync(h, gymId);
        return (gymId, moderator);
    }

    private static async Task<Guid?> HomeAsync(WallTestHarness h, User user)
    {
        await using var db = h.CreateContext();
        return (await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id)).HomeWallId;
    }

    private static CurrentUserService Account(WallTestHarness h, User user, PublicWallsSwitch publicWalls)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "subject-" + user.Id), new Claim(ClaimTypes.Name, user.DisplayName),
            new Claim("uid", user.Id.ToString()),
        };
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Cookies")) });
        return new CurrentUserService(
            new BlocwerkSettings(), h.DbContextFactory, Substitute.For<IPasswordLoginService>(), Substitute.For<ITotpService>(),
            accessor: accessor, publicReads: new PublicOnlyDbContextFactory(h.RootContextFactory, publicWalls));
    }
}
