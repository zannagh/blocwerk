// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication;
using Blocwerk.Authentication.Kiosk;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Visits;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// One-time visitor links for the companion app, opened from a universal link: what the link is (the landing page's
/// <see cref="VisitLanding.Decide"/>), and starting the visit (<see cref="VisitController.Start"/>'s redemption). Starting
/// answers with the same visit cookie the browser gets, so the app's HTTP client (or its web view) then views the wall
/// read-only, as a browser visitor does, until the visit ends.
/// </summary>
/// <remarks>
/// For guests: nobody signed in uses a link (a member is told to go to the wall, anybody else that the link is for
/// guests), and a kiosk tablet never does. A read never uses the link, because link previews fetch it. The token is
/// 256 random bits; both routes are limited per address like the feed. <c>[Authorize]</c> with <c>[AllowAnonymous]</c>:
/// the route declares its authorization (so a device key resolves its owner, to tell a member apart) and admits
/// everybody, since a guest has no credential yet. Starting checks the antiforgery token <c>GET</c> handed out, as the
/// landing page's form does.
/// </remarks>
[ApiController]
[Route("api/v1/visit/{token}")]
[Authorize]
[AllowAnonymous]
[EnableRateLimiting(FeedEndpoints.RateLimitPolicy)]
[Produces("application/json")]
public sealed class VisitApiController(
    IWallVisitService visits,
    VisitGrantCookie visitCookie,
    IKioskContext kioskContext,
    IAntiforgery antiforgery) : ControllerBase
{
    /// <summary>The refusal of a start without the antiforgery token (and its cookie) that <c>GET</c> handed out.</summary>
    public const string MissingAntiforgery =
        "Send the antiforgery token from GET /api/v1/visit/{token} in its header, with the cookie that answer set.";

    /// <summary>What the link is for this caller: Invalid, Expired, Used, Open, GoToWall or SignedIn.</summary>
    [HttpGet]
    [ProducesResponseType<VisitLinkResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<VisitLinkResponse>> Get(string token, CancellationToken ct)
    {
        var (link, state) = await DecideAsync(token, ct);
        var answer = VisitLinkResponse.From(link, state);
        if (state is VisitLandingState.Open or VisitLandingState.Used)
        {
            // The landing page's form carries an antiforgery token; the app gets the same pair here (the cookie on the
            // response, the request token in the answer) and sends the token back as a header when it starts the visit.
            Response.Headers.CacheControl = "no-store";
            answer = answer with { Antiforgery = new VisitAntiforgery(AuthenticationServices.AntiforgeryHeaderName, antiforgery.GetAndStoreTokens(HttpContext).RequestToken) };
        }

        return Ok(answer);
    }

    /// <summary>
    /// Uses the link and starts the visit: 200 with the wall and the visit's end, and the visit cookie. The same
    /// <c>claim</c> again (a retry) gets the same visit. A link that is unknown, expired or used by another device, or a
    /// caller who is signed in, is 409 with the state as <c>GET</c> answers it; those are decided first, so a signed-in app
    /// is told SignedIn (or GoToWall) and not that it lacks the guest's antiforgery token. Then a missing claim or
    /// antiforgery token is 400.
    /// </summary>
    /// <remarks>
    /// The antiforgery check is the landing page form's, made in the action rather than by
    /// <c>[ValidateAntiForgeryToken]</c>: the filter would answer every signed-in caller 400 before the action could
    /// tell it the link is not for it.
    /// </remarks>
    [HttpPost("start")]
    [ProducesResponseType<VisitLinkResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<VisitLinkResponse>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<VisitLinkResponse>> Start(string token, [FromBody] VisitStartRequest? body, CancellationToken ct)
    {
        await kioskContext.InitializeAsync();
        if (kioskContext.IsKiosk)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        // Signed in (a member is sent to the wall, anybody else told the link is for guests), unknown or expired: no
        // redemption. Open, used by another claim, or this claim's own visit: the redemption decides.
        var (link, state) = await DecideAsync(token, ct);
        if (User.Identity?.IsAuthenticated == true || state is VisitLandingState.Invalid or VisitLandingState.Expired)
        {
            return Conflict(VisitLinkResponse.From(link, state));
        }

        if (body?.Claim is not { } claim || claim == Guid.Empty)
        {
            return BadRequest(new ApiErrorResponse("Send a claim: a random id this device keeps for the link."));
        }

        if (!await antiforgery.IsRequestValidAsync(HttpContext))
        {
            return BadRequest(new ApiErrorResponse(MissingAntiforgery));
        }

        var grant = await visits.RedeemAsync(token, claim, ct);
        if (grant is null)
        {
            var (now, after) = await DecideAsync(token, ct);
            return Conflict(VisitLinkResponse.From(now, after));
        }

        visitCookie.Write(HttpContext, grant);
        return Ok(VisitLinkResponse.From(link, VisitLandingState.GoToWall) with { ExpiresAt = grant.ExpiresAt });
    }

    private async Task<(VisitLinkLookup Link, VisitLandingState State)> DecideAsync(string token, CancellationToken ct)
    {
        var link = VisitLinkTokens.IsWellFormed(token) ? await visits.LookUpAsync(token, ct) : VisitLinkLookup.NotFound;
        var signedIn = User.Identity?.IsAuthenticated == true;
        var isMember = signedIn && link.WallId != Guid.Empty && await visits.CallerIsMemberAsync(link.WallId, ct);
        return (link, VisitLanding.Decide(link, signedIn, isMember, visitCookie.Read(HttpContext)));
    }
}
