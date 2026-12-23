// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Apple;
using Blocwerk.Authentication.Controllers;
using Blocwerk.Authentication.OAuth;
using Blocwerk.Authentication.Providers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.AppleWeb;

/// <summary>
/// <c>/account/callback</c> for Apple, run through the real <see cref="AccountController"/> against
/// <see cref="AppleWebHarness"/>: each call is one browser request whose cookies the test chooses.
/// </summary>
internal sealed class AppleAccountControllerBed : IDisposable
{
    // The controller's own purposes and cookie names; the test plants intents exactly as /account/link and
    // /account/reauth write them.
    private const string LinkIntentPurpose = "Blocwerk.AccountLink.v1";
    private const string ReauthIntentPurpose = "Blocwerk.AccountReauth.v1";

    private readonly IDataProtectionProvider protection = new EphemeralDataProtectionProvider();

    public AppleWebHarness Harness { get; } = new();

    /// <summary>Who the session is signed in as; unset, it throws as for a signed-out browser.</summary>
    public ICurrentUserService CurrentUser { get; } = Substitute.For<ICurrentUserService>();

    /// <summary>Receives the cookie sign-ins the controller makes.</summary>
    public IAuthenticationService Authentication { get; } = Substitute.For<IAuthenticationService>();

    /// <summary>
    /// One whole Apple round trip ending in <c>/account/callback</c>, with Apple vouching for <paramref name="subject"/>.
    /// The completing browser sends <paramref name="cookies"/> and, unless <paramref name="relayed"/>, the round-trip
    /// cookie <c>/account/external</c> left for this state. <paramref name="tokenNonce"/> overrides the nonce Apple's token
    /// answers (another round trip's code).
    /// </summary>
    public async Task<(IActionResult Result, HttpContext Http)> AppleCallbackAsync(
        string subject,
        string? cookies = null,
        string? state = null,
        bool relayed = false,
        string? tokenNonce = null,
        bool persistent = false)
    {
        state ??= Guid.NewGuid().ToString();
        var code = $"code-{Guid.NewGuid():N}";
        var rawNonce = AppleWebSignIn.NewRawNonce();
        var roundTrip = RoundTripCookie(state, rawNonce, persistent);
        Assert.True(Harness.Web.AcceptCallback(state, code, null));
        Harness.NextIdToken = Harness.Apple.IdToken(subject, AppleWebSignIn.AuthorizeParameters(tokenNonce ?? rawNonce)["nonce"]);

        var sent = new[] { relayed ? null : roundTrip, cookies }.Where(c => c is not null);
        var (controller, http) = Controller(string.Join("; ", sent));
        return (await controller.Callback(code, state), http);
    }

    /// <summary>The round-trip cookie <c>/account/external?provider=apple</c> writes for <paramref name="state"/>.</summary>
    public string RoundTripCookie(string state, string rawNonce, bool persistent = false)
    {
        var start = new DefaultHttpContext();
        new OAuthRoundTripCookie(protection).Write(start.Response, state, AppleWebSettings.Provider, rawNonce, persistent);
        return SetCookie(start.Response, OAuthRoundTripCookie.NameFor(state, secure: false))!;
    }

    /// <summary>The controller for one request carrying <paramref name="cookies"/>.</summary>
    public (AccountController Controller, HttpContext Http) Controller(string? cookies = null)
    {
        cookies = string.IsNullOrEmpty(cookies) ? null : cookies;
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(Authentication).BuildServiceProvider(),
        };
        if (cookies is not null)
        {
            http.Request.Headers.Cookie = cookies;
        }

        var url = Substitute.For<IUrlHelper>();
        url.IsLocalUrl(Arg.Any<string>()).Returns(true);
        var tickets = Substitute.For<IAccountReauthTicketStore>();
        tickets.Issue(Arg.Any<Guid>()).Returns("ticket");
        var controller = new AccountController(
            null!, new RedirectUriProvider(), null!, CurrentUser, Harness.Db, null!, null!, null!, null!, null!,
            Substitute.For<IKioskContext>(), tickets, protection, Harness.Web, null!)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            Url = url,
            TempData = new TempDataDictionary(http, Substitute.For<ITempDataProvider>()),
        };
        return (controller, http);
    }

    /// <summary>Signs the session in as <paramref name="user"/>.</summary>
    public void SignedInAs(User user) => CurrentUser.GetCurrentUserAsync().Returns(user);

    /// <summary>The link intent <c>/account/link?provider=apple</c> leaves for the round trip <paramref name="state"/>.</summary>
    public string LinkIntent(Guid userId, string state) =>
        $"bw_link_intent_{OAuthRoundTripCookie.StateHash(state)}={Protect(LinkIntentPurpose, $"{userId:N}|apple|{Expiry()}|{state}")}";

    /// <summary>The step-up intent <c>/account/reauth</c> leaves for the round trip <paramref name="state"/>.</summary>
    public string ReauthIntent(Guid userId, string state) =>
        $"bw_reauth_intent={Protect(ReauthIntentPurpose, $"{userId:N}|apple|{Expiry()}|{state}")}";

    /// <summary>The <c>name=value</c> a response set for <paramref name="name"/>, or null.</summary>
    public static string? SetCookie(HttpResponse response, string name) =>
        response.Headers.SetCookie
            .Select(header => header!.Split(';')[0])
            .FirstOrDefault(pair => pair.StartsWith(name + "=", StringComparison.Ordinal) && pair.Length > name.Length + 1);

    public void Dispose() => Harness.Dispose();

    private string Protect(string purpose, string payload) => protection.CreateProtector(purpose).Protect(payload);

    private static long Expiry() => DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
}
