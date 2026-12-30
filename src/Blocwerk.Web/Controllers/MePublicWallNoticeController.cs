// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// <c>/api/v1/me/public-wall-notice</c>: the one-time notice that visitors can read what a member of a public wall writes.
/// Until somebody has seen it, here or on the website, visitors read none of their comments unless they share their info.
/// </summary>
/// <remarks>A linked device key only, like the other routes of the app; a personal, wall or kiosk key is refused.</remarks>
[ApiController]
[Route("api/v1/me/public-wall-notice")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MePublicWallNoticeController(IPublicWallNoticeService notices) : ControllerBase
{
    /// <summary>The notice to show, or 204 when there is nothing to tell.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<PublicWallNoticeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        await notices.CurrentAsync(ct) is { } notice
            ? Ok(new PublicWallNoticeResponse(notice.Walls, notice.Shares, notice.LeftOut, notice.CommentsSince, notice.AsOf))
            : NoContent();

    /// <summary>Marks the notice as seen, once the person has closed it. 204, also when there was none.</summary>
    [HttpPost("seen")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Seen([FromBody] PublicWallNoticeSeenRequest request, CancellationToken ct)
    {
        if (request.AsOf is not { } asOf)
        {
            return BadRequest(new ApiErrorResponse("Send the asOf of the notice that was read."));
        }

        try
        {
            await notices.CloseAsync(asOf, ct);
            return NoContent();
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch (KioskRestrictedException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(ex.Message));
        }
    }
}
