// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// <c>/open</c>: where the installed web app and the Android app start (<see cref="OpenAppEntry"/>). No page, only a
/// redirect that nothing keeps, as the answer changes with signing in.
/// </summary>
/// <remarks>The service worker answers it without a network as it does <c>/walls</c> (service-worker.js).</remarks>
[ApiController]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class OpenAppController : ControllerBase
{
    private readonly GuestWalls guests;
    private readonly IKioskContext kiosk;

    public OpenAppController(GuestWalls guests, IKioskContext kiosk)
    {
        this.guests = guests;
        this.kiosk = kiosk;
    }

    /// <summary>302 to the start page of this reader.</summary>
    [HttpGet("/open")]
    public async Task<IActionResult> Get()
    {
        await kiosk.InitializeAsync();
        Response.Headers.CacheControl = "no-store";
        var signedIn = User.Identity?.IsAuthenticated == true;
        return Redirect(OpenAppEntry.Target(OpenAppEntry.IsGuestBrowse(signedIn, guests, kiosk)));
    }
}
