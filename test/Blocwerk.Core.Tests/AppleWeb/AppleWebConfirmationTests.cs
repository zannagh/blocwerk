// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Apple;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.AppleWeb;

/// <summary>
/// An Apple ID linked in the app counts on the web only once its owner confirmed it there with another sign-in of the
/// account: until then it opens no web session and passes no step-up.
/// </summary>
public sealed class AppleWebConfirmationTests : IDisposable
{
    private const string Sub = "001.app.linked";

    private readonly AppleAccountControllerBed bed = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AppleSessionUsesTheSealedChoice(bool persistent)
    {
        await bed.AppleCallbackAsync("001.new", persistent: persistent);
        await bed.Authentication.Received().SignInAsync(
            Arg.Any<HttpContext>(), Arg.Any<string>(), Arg.Any<System.Security.Claims.ClaimsPrincipal>(),
            Arg.Is<AuthenticationProperties>(p => p.IsPersistent == persistent && p.ExpiresUtc.HasValue == persistent));
    }

    [Fact]
    public async Task AnAppLinkedAppleId_WithoutConfirmation_OpensNoWebSession()
    {
        await AddUserAsync("Ada", passwordHash: "hash", appLinked: Sub);

        var (result, http) = await bed.AppleCallbackAsync(Sub);

        Assert.Equal("/oauth-select?apple=confirm", Assert.IsType<RedirectResult>(result).Url);
        Assert.NotNull(AppleAccountControllerBed.SetCookie(http.Response, AppleConfirmCookie.PlainName));
        await AssertNoSignInAsync();
    }

    [Fact]
    public async Task ASignInWithThePassword_ConfirmsNothingByItself_ButAsksOnTheConfirmationPage()
    {
        var user = await AddUserAsync("Ada", passwordHash: "hash", appLinked: Sub);
        var (_, first) = await bed.AppleCallbackAsync(Sub);

        var (asked, _) = await SignInWithPasswordAsync(user, first);

        Assert.Equal("/account/apple-confirm?returnUrl=%2Fwalls", Assert.IsType<LocalRedirectResult>(asked).Url);
        Assert.False(await bed.Harness.Trust.IsTrustedAsync(user.Id, Sub));
        var (again, _) = await bed.AppleCallbackAsync(Sub);
        Assert.Equal("/oauth-select?apple=confirm", Assert.IsType<RedirectResult>(again).Url);
    }

    [Fact]
    public async Task ConfirmingOnThePage_LetsTheAppleIdOpenAWebSession()
    {
        var user = await AddUserAsync("Ada", passwordHash: "hash", appLinked: Sub);
        var (_, first) = await bed.AppleCallbackAsync(Sub);
        var (_, signedIn) = await SignInWithPasswordAsync(user, first);
        bed.SignedInAs(user);

        var (page, pageHttp) = bed.Controller(ConfirmCookie(signedIn));
        var link = await bed.Harness.Web.Confirmation.PendingAsync(pageHttp.Request, user.Id);
        Assert.Equal("iPhone: Ada's iPhone", link!.LinkedFrom);
        var answer = await page.AppleConfirm("confirm", "/walls");
        Assert.Equal("/walls", Assert.IsType<LocalRedirectResult>(answer).Url);
        bed.Authentication.ClearReceivedCalls();

        var (result, _) = await bed.AppleCallbackAsync(Sub);

        Assert.Equal("/walls", Assert.IsType<LocalRedirectResult>(result).Url);
        await bed.Authentication.Received(1).SignInAsync(
            Arg.Any<HttpContext>(), Arg.Any<string>(), Arg.Any<System.Security.Claims.ClaimsPrincipal>(), Arg.Any<AuthenticationProperties>());
    }

    /// <summary>What happened to two-factor is told whichever way the owner comes in.</summary>
    [Fact]
    public async Task ASignInWithApple_GoesByWayOfTheTwoFactorNotice()
    {
        var owner = await bed.Harness.Web.FindOrCreateUserAsync("001.new", null);
        await using (var db = bed.Harness.Db.CreateDbContext())
        {
            await SecondFactorRows.NoteAsync(db, owner!.Id, SecondFactorEvent.SwitchedOff, DateTimeOffset.UtcNow);
        }

        var (result, _) = await bed.AppleCallbackAsync("001.new");

        Assert.Equal("/account/sign-in-notice?returnUrl=%2Fwalls", Assert.IsType<LocalRedirectResult>(result).Url);
    }

    [Fact]
    public async Task RemovingOnThePage_UnlinksTheAppleId()
    {
        var user = await AddUserAsync("Ada", passwordHash: "hash", appLinked: Sub);
        var (_, first) = await bed.AppleCallbackAsync(Sub);
        var (_, signedIn) = await SignInWithPasswordAsync(user, first);
        bed.SignedInAs(user);

        var (page, _) = bed.Controller(ConfirmCookie(signedIn));
        var answer = await page.AppleConfirm("remove", "/walls");

        Assert.Equal("/profile?link=apple_removed", Assert.IsType<RedirectResult>(answer).Url);
        Assert.False(await bed.Harness.Links.IsLinkedAsync(user.Id));
    }

    [Fact]
    public async Task ThePage_AnswersNothing_BeforeASignInWithAnotherMethod()
    {
        var user = await AddUserAsync("Ada", passwordHash: "hash", appLinked: Sub);
        var (_, first) = await bed.AppleCallbackAsync(Sub);
        bed.SignedInAs(user);

        var (page, pageHttp) = bed.Controller(ConfirmCookie(first));
        Assert.Null(await bed.Harness.Web.Confirmation.PendingAsync(pageHttp.Request, user.Id));
        await page.AppleConfirm("confirm", "/walls");

        Assert.False(await bed.Harness.Trust.IsTrustedAsync(user.Id, Sub));
    }

    [Fact]
    public async Task ASignInToAnotherAccount_ConfirmsNothing()
    {
        await AddUserAsync("Ada", passwordHash: "hash", appLinked: Sub);
        var other = await AddUserAsync("Mallory", passwordHash: "hash");
        var (_, first) = await bed.AppleCallbackAsync(Sub);

        var (asked, signedIn) = await SignInWithPasswordAsync(other, first);
        Assert.Equal("/walls", Assert.IsType<LocalRedirectResult>(asked).Url);
        Assert.Null(ConfirmCookie(signedIn));
        bed.Authentication.ClearReceivedCalls();

        var (result, _) = await bed.AppleCallbackAsync(Sub);
        Assert.Equal("/oauth-select?apple=confirm", Assert.IsType<RedirectResult>(result).Url);
        await AssertNoSignInAsync();
    }

    [Fact]
    public async Task TheDeletionStepUp_RefusesAnUnconfirmedAppLink_AndAcceptsItOnceConfirmed()
    {
        var user = await AddUserAsync("Ada", passwordHash: "hash", appLinked: Sub);
        bed.SignedInAs(user);

        var (refused, _) = await bed.AppleCallbackAsync(Sub, bed.ReauthIntent(user.Id, "s-1"), "s-1");
        Assert.EndsWith("?reauth_error=apple_unconfirmed", Assert.IsType<RedirectResult>(refused).Url);

        Assert.True(await bed.Harness.Trust.ConfirmAsync(user.Id, Sub));
        var (accepted, _) = await bed.AppleCallbackAsync(Sub, bed.ReauthIntent(user.Id, "s-2"), "s-2");
        Assert.EndsWith("=ticket", Assert.IsType<RedirectResult>(accepted).Url);
    }

    [Fact]
    public async Task AWebLink_TheAccountsOwnAppleId_AndAnAppLinkWithNoOtherWayIn_NeedNoConfirmation()
    {
        var webLinked = await AddUserAsync("Web", passwordHash: "hash");
        await bed.Harness.Web.LinkAsync(webLinked.Id, "001.web");
        var madeByApple = await bed.Harness.Web.FindOrCreateUserAsync("001.origin", null);
        var appleOnly = await AddUserAsync("NoOther", passwordHash: null, appLinked: "001.only", identifier: "NoOther");
        var withPassword = await AddUserAsync("Pw", passwordHash: "hash", appLinked: "001.pw");

        var labelledWeb = await AddUserAsync("Label", passwordHash: "hash", appLinked: "001.label", linkedFrom: "Web");

        Assert.True(await bed.Harness.Trust.IsTrustedAsync(webLinked.Id, "001.web"));
        Assert.False(await bed.Harness.Trust.IsTrustedAsync(labelledWeb.Id, "001.label"), "only the flag counts");
        Assert.True(await bed.Harness.Trust.IsTrustedAsync(madeByApple!.Id, "001.origin"));
        Assert.True(await bed.Harness.Trust.IsTrustedAsync(appleOnly.Id, "001.only"));
        Assert.False(await bed.Harness.Trust.IsTrustedAsync(withPassword.Id, "001.pw"));
        Assert.False(await bed.Harness.Trust.IsTrustedAsync(withPassword.Id, "001.web"));
    }

    [Fact]
    public async Task AnAbandonedLinkIntent_IsNotCompletedByALaterSignInWithAnotherAppleId()
    {
        var user = await AddUserAsync("Ada", passwordHash: "hash");
        bed.SignedInAs(user);

        var (result, _) = await bed.AppleCallbackAsync("001.stranger", bed.LinkIntent(user.Id, "abandoned"));

        Assert.Equal("/walls", Assert.IsType<LocalRedirectResult>(result).Url);
        await using var db = bed.Harness.Db.CreateDbContext();
        Assert.False(await db.AppleLinks.AnyAsync(l => l.UserId == user.Id));
    }

    [Fact]
    public async Task ALinkIntent_CompletesTheRoundTripItStarted()
    {
        var user = await AddUserAsync("Ada", passwordHash: "hash");
        bed.SignedInAs(user);

        var (result, _) = await bed.AppleCallbackAsync("001.mine", bed.LinkIntent(user.Id, "s-link"), "s-link");

        Assert.Equal("/profile?link=linked", Assert.IsType<RedirectResult>(result).Url);
        Assert.True(await bed.Harness.Web.IsLinkedToAsync(user.Id, "001.mine"));
    }

    [Fact]
    public async Task ACallbackRelayedIntoAnotherBrowser_OrAnotherRoundTripsCode_SignsNobodyIn()
    {
        await bed.Harness.Web.FindOrCreateUserAsync("001.origin", null);

        var (relayed, _) = await bed.AppleCallbackAsync("001.origin", relayed: true);
        var (foreign, _) = await bed.AppleCallbackAsync("001.origin", tokenNonce: AppleWebSignIn.NewRawNonce());

        Assert.Equal("/account/login?error=auth_failed&keep=0", Assert.IsType<RedirectResult>(relayed).Url);
        Assert.Equal("/account/login?error=auth_failed&keep=0", Assert.IsType<RedirectResult>(foreign).Url);
        await AssertNoSignInAsync();

        var (own, _) = await bed.AppleCallbackAsync("001.origin");
        Assert.Equal("/walls", Assert.IsType<LocalRedirectResult>(own).Url);
    }

    public void Dispose() => bed.Dispose();

    private Task AssertNoSignInAsync() =>
        bed.Authentication.DidNotReceive().SignInAsync(
            Arg.Any<HttpContext>(), Arg.Any<string>(), Arg.Any<System.Security.Claims.ClaimsPrincipal>(), Arg.Any<AuthenticationProperties>());

    /// <summary>A password sign-in of <paramref name="user"/> in the browser the Apple round trip <paramref name="after"/> ended in.</summary>
    private async Task<(IActionResult Result, HttpContext Http)> SignInWithPasswordAsync(User user, HttpContext after)
    {
        var (controller, http) = bed.Controller(ConfirmCookie(after));
        return (await controller.CompletePasswordSignInAsync(user, null, isPersistent: false), http);
    }

    private static string? ConfirmCookie(HttpContext http) =>
        AppleAccountControllerBed.SetCookie(http.Response, AppleConfirmCookie.PlainName);

    private async Task<User> AddUserAsync(
        string name,
        string? passwordHash,
        string? appLinked = null,
        string? identifier = null,
        string linkedFrom = "iPhone: Ada's iPhone")
    {
        await using var db = bed.Harness.Db.CreateDbContext();
        var user = new User
        {
            Identifier = identifier ?? $"{name}__gh|{Guid.NewGuid():N}",
            DisplayName = name,
            PasswordHash = passwordHash,
        };
        db.Users.Add(user);
        if (appLinked is not null)
        {
            db.AppleLinks.Add(new AppleLink
            {
                UserId = user.Id,
                Subject = appLinked,
                LinkedAt = DateTimeOffset.UtcNow,
                LinkedFrom = linkedFrom,
            });
        }

        await db.SaveChangesAsync();
        return user;
    }
}
