// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Who may see and change an account's job priority: site admins, and nobody through a kiosk or an API key.</summary>
public class AccountPriorityServiceTests
{
    [Fact]
    public async Task ASiteAdmin_SetsAndClearsIt()
    {
        using var h = new WallTestHarness();
        var target = await JobPriorityOrderTests.AddUserAsync(h, IdentityRole.User, null);
        var service = await SiteAdminServiceAsync(h);

        await service.SetAsync(target, 4);
        var set = await service.GetAsync(target);
        await service.SetAsync(target, null);
        var cleared = await service.GetAsync(target);

        Assert.Equal((4, 0), (set!.Stored, set.Default));
        Assert.Null(cleared!.Stored);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    public async Task APriorityOutsideZeroToFive_IsRefused(int priority)
    {
        using var h = new WallTestHarness();
        var service = await SiteAdminServiceAsync(h);

        await Assert.ThrowsAsync<UserFacingException>(() => service.SetAsync(h.Owner.Id, priority));
    }

    [Fact]
    public async Task AnybodyElse_SeesAndChangesNothing_NotEvenTheirOwn()
    {
        using var h = new WallTestHarness();
        var service = Service(h);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAsync(h.Owner.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SetAsync(h.Owner.Id, 5));
    }

    [Fact]
    public async Task AnApiKeySession_ChangesNothing()
    {
        using var h = new WallTestHarness();
        var key = Substitute.For<IApiKeySessionContext>();
        key.IsApiKeySession.Returns(true);
        var service = await SiteAdminServiceAsync(h, apiKey: key);

        await Assert.ThrowsAnyAsync<Exception>(() => service.SetAsync(h.Owner.Id, 5));
    }

    private static async Task<AccountPriorityService> SiteAdminServiceAsync(WallTestHarness h, IApiKeySessionContext? apiKey = null)
    {
        await h.SeedWallAsync(0);
        await using var db = h.CreateContext();
        await db.Users.IgnoreQueryFilters().Where(u => u.Id == h.Owner.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, IdentityRole.Admin));
        return Service(h, apiKey);
    }

    private static AccountPriorityService Service(WallTestHarness h, IApiKeySessionContext? apiKey = null) =>
        new(h.DbContextFactory, h.CurrentUser, NullLogger<AccountPriorityService>.Instance, null, apiKey);
}
