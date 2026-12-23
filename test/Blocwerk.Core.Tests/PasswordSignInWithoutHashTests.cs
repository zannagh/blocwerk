// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Controllers;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// An account with a login name but no password hash (as every account on the staging copy) is refused by password
/// sign-in exactly like a login name nobody has.
/// </summary>
public class PasswordSignInWithoutHashTests
{
    [Theory]
    [InlineData("climber")]
    [InlineData("nobody")]
    public async Task PasswordLogin_WithoutAHash_IsTheGenericFailure(string loginUsername)
    {
        using var h = new WallTestHarness();
        await using (var db = h.DbContextFactory.CreateDbContext())
        {
            db.Users.Add(new User { Identifier = "staging__12345", LoginUsername = "climber", PasswordHash = null });
            await db.SaveChangesAsync();
        }

        var result = await Controller(h).PasswordLogin(loginUsername, "any-password-1");

        Assert.Equal("/oauth-select?perror=1&keep=0", Assert.IsType<RedirectResult>(result).Url);
    }

    private static AccountController Controller(WallTestHarness h)
    {
        var passwords = new PasswordService();
        var url = Substitute.For<IUrlHelper>();
        url.IsLocalUrl(Arg.Any<string>()).Returns(true);

        // No TOTP or cookie collaborator: the refusal must come before any of them is needed.
        return new AccountController(
            null!, null!, null!, null!, null!, null!, new PasswordLoginService(h.DbContextFactory, passwords), passwords,
            new LoginLockoutService(h.DbContextFactory), null!, null!, null!, new EphemeralDataProtectionProvider(), null!, null!)
        {
            Url = url,
        };
    }
}
