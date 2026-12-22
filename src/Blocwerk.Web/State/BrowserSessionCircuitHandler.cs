// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Blocwerk.Web.State;

/// <summary>
/// Ends an open page whose session is over (<see cref="BrowserSessionCheck"/>). The cookie is only read with a request,
/// and an open page makes none, so it asks on every click instead: the click is dropped and the page leaves for the
/// signed-out page. A page nobody touches does nothing, and is caught at the first touch.
/// </summary>
/// <param name="authentication">Whose page it is.</param>
/// <param name="check">The verdict on the session.</param>
/// <param name="currentUser">Its remembered person goes with the session.</param>
/// <param name="navigation">Leads to the signed-out page.</param>
/// <param name="own">Whether the page ended the session itself and is on its way out already.</param>
/// <param name="logger">Notes the ending.</param>
public sealed class BrowserSessionCircuitHandler(
    AuthenticationStateProvider authentication,
    BrowserSessionCheck check,
    ICurrentUserService currentUser,
    NavigationManager navigation,
    OwnSignOut own,
    ILogger<BrowserSessionCircuitHandler> logger) : CircuitHandler
{
    /// <summary>Where a page goes whose session is over: signed out there, unless the browser signed in again since.</summary>
    internal const string EndedPath = "/account/logout?ended=true";

    private bool over;
    private bool left;

    /// <inheritdoc />
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next) =>
        async context =>
        {
            if (!await IsOverAsync())
            {
                await next(context);
            }
        };

    /// <summary>Whether the page's session is over; the first time it is, the page leaves.</summary>
    /// <returns>True when nothing may run here any more.</returns>
    internal async Task<bool> IsOverAsync()
    {
        if (over)
        {
            Leave();
            return true;
        }

        var principal = (await authentication.GetAuthenticationStateAsync()).User;
        if (principal.Identity?.IsAuthenticated != true || principal.IsApiKeyPrincipal())
        {
            return false;
        }

        var verdict = await check.JudgeAsync(principal);
        if (verdict == BrowserSessionVerdict.Live)
        {
            return false;
        }

        over = true;
        currentUser.InvalidateCache();
        logger.LogInformation("An open page is signed out: {Verdict}", verdict);
        Leave();
        return true;
    }

    // The click is dropped either way; if leaving failed, the next one tries again.
    private void Leave()
    {
        if (left || own.UnderWay)
        {
            return;
        }

        try
        {
            navigation.NavigateTo(EndedPath, forceLoad: true);
            left = true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not lead an ended page to the signed-out page");
        }
    }
}
