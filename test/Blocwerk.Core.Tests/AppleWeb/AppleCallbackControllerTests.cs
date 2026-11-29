// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Controllers;
using Blocwerk.Authentication.Providers;
using Blocwerk.Authentication.Resources;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.AppleWeb;

/// <summary>
/// Apple's cross-site form POST to <c>/oauth-callback/apple</c>: accepted only for a state this server issued for Apple,
/// once, then a 303 into the usual <c>/signing-in</c> GET chain. It parks the code for that state and nothing more.
/// </summary>
public sealed class AppleCallbackControllerTests : IDisposable
{
    private readonly AppleWebHarness harness = new();
    private readonly RedirectUriProvider redirects = new();

    [Fact]
    public void AKnownState_ParksTheCodeForThatState_And303sIntoSigningIn()
    {
        Begin("state-1");

        var (result, http) = Post("state-1", "code-1", user: """{"name":{"firstName":"Ada"}}""");

        Assert.Equal(StatusCodes.Status303SeeOther, result.StatusCode);
        Assert.Equal("/signing-in?state=state-1&code=code-1", http.Response.Headers.Location.ToString());
        Assert.True(harness.Web.TryTakeTicket("code-1", "state-1", out var ticket));
        Assert.Equal("Ada", ticket.Name);
    }

    [Fact]
    public void AnUnknownState_OrOneIssuedForAnotherProvider_IsRefused()
    {
        Begin("state-1");
        redirects.AddRedirectUri("state-gh", new RedirectSettings { Uri = "x", Provider = "github" });

        var (_, unknown) = Post("state-x", "code-1");
        var (_, github) = Post("state-gh", "code-2");

        Assert.Equal("/account/login?error=auth_failed", unknown.Response.Headers.Location.ToString());
        Assert.Equal("/account/login?error=auth_failed", github.Response.Headers.Location.ToString());
        Assert.False(harness.Web.TryTakeTicket("code-1", "state-x", out _));
        Assert.False(harness.Web.TryTakeTicket("code-2", "state-gh", out _));
    }

    [Fact]
    public void AStateIsSpentByItsFirstCallback()
    {
        Begin("state-1");
        Post("state-1", "code-1");

        var (_, replay) = Post("state-1", "code-2");

        Assert.Equal("/account/login?error=auth_failed", replay.Response.Headers.Location.ToString());
        Assert.False(harness.Web.TryTakeTicket("code-2", "state-1", out _));
    }

    [Fact]
    public void ACancelAtApple_GoesBackToTheLoginPage()
    {
        Begin("state-1");

        var (_, http) = Post("state-1", code: null, error: "user_cancelled_authorize");

        Assert.Equal("/account/login?error=cancelled", http.Response.Headers.Location.ToString());
    }

    public void Dispose() => harness.Dispose();

    // The server-side half of the authorize leg as /account/external runs it: the state, issued for Apple.
    private void Begin(string state) =>
        redirects.AddRedirectUri(state, new RedirectSettings { Uri = "https://blocwerk.test/account/callback", Provider = "apple" });

    private (StatusCodeResult Result, HttpContext Http) Post(
        string state,
        string? code,
        string? user = null,
        string? error = null)
    {
        var http = new DefaultHttpContext();
        var controller = new AppleCallbackController(harness.Web, redirects)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
        return (Assert.IsType<StatusCodeResult>(controller.Callback(state, code, user, error)), http);
    }
}
