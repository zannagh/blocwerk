// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Authentication.View3D;
using Blocwerk.Web.Access;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Visits;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The companion app's 3D view: <c>GET /api/v1/walls/{w}/view3d</c> says whether the wall's 3D view opens for the
/// caller, and <c>POST …/view3d/session</c> makes a one-time URL that the app opens in a web view to show the web's 3D
/// page, read-only, for an hour.
/// </summary>
/// <remarks>
/// Device key only; members only (404 for anyone else, as for an unknown wall). The status uses the 3D page's own
/// checks (<see cref="IWall3DViewService.StatusAsync"/>), so the admin running an update sees Ok as on the web. The
/// URL's token is signed for this session and stored hashed (<see cref="View3DSessionStore"/>); it is never the
/// device key and is not derived from it.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/view3d")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceView3DController(
    IWall3DViewService views,
    View3DSessionStore sessions,
    View3DSessionToken tokens,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    BlocwerkSettings settings) : ControllerBase
{
    /// <summary>The 409 message when the 3D view does not open.</summary>
    public const string NotOpenMessage = "This wall's 3D view is not available right now.";

    /// <summary>Whether the wall's 3D view opens for the caller.</summary>
    [HttpGet]
    [EnableRateLimiting(FeedEndpoints.RateLimitPolicy)]
    [ProducesResponseType<View3DStatusResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Status(Guid wallId, CancellationToken ct)
    {
        var status = await StatusOrNullAsync(wallId, ct);
        return status is null ? NotFound() : Ok(new View3DStatusResponse(status.Value.ToString()));
    }

    /// <summary>Makes a one-time URL for the wall's 3D page, on the boulder given.</summary>
    [HttpPost("session")]
    [AllowGuest("Opens the 3D view: a read, although it makes a one-time link.")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<View3DSessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Session(Guid wallId, [FromBody] View3DSessionRequest? body, CancellationToken ct)
    {
        var status = await StatusOrNullAsync(wallId, ct);
        if (status is null)
        {
            return NotFound();
        }

        if (status != Wall3DViewStatus.Ok)
        {
            return Conflict(new ApiErrorResponse(NotOpenMessage));
        }

        if (User.GetApiKeyId() is not { } keyId)
        {
            return Unauthorized();
        }

        var user = await currentUser.GetCurrentUserAsync();
        View3DSessionLink? link;
        try
        {
            link = await sessions.CreateAsync(
                user.Id,
                keyId,
                wallId,
                body?.BoulderId,
                (linkId, redeemBy) => tokens.Issue(new View3DSessionClaims(linkId, user.Id, wallId, body?.BoulderId, redeemBy)),
                ct);
        }
        catch (View3DSessionLimitException ex)
        {
            return StatusCode(StatusCodes.Status429TooManyRequests, new ApiErrorResponse(ex.Message));
        }

        if (link is null)
        {
            return NotFound();
        }

        var page = View3DViewerPaths.PageOf(wallId, body?.BoulderId);
        var url = $"{PublicBaseUrl.Of(settings, Request)}{page}{(page.Contains('?') ? '&' : '?')}"
            + $"{View3DViewerPaths.TokenQueryKey}={Uri.EscapeDataString(link.Token)}";
        return Ok(new View3DSessionResponse(url, link.RedeemBy));
    }

    /// <summary>The 3D status for a member; null for anyone who is not one (or a wall that does not exist).</summary>
    private async Task<Wall3DViewStatus?> StatusOrNullAsync(Guid wallId, CancellationToken ct)
    {
        try
        {
            if (await WallCaller.ReadAsync(contexts, currentUser, wallId, ct) is not { IsMember: true })
            {
                return null;
            }

            var status = await views.StatusAsync(wallId, ct);
            return status == Wall3DViewStatus.NotFound ? null : status;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
