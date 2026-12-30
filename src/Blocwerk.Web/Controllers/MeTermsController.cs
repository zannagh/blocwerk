// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// <c>POST /api/v1/me/terms</c>: the app's one-time agreement to the community rules, for an account that has only ever
/// used the app and so never met the web's notice. The date shows in <c>termsAcceptedAt</c> of <c>GET /api/v1/me/account</c>.
/// </summary>
/// <remarks>A linked device key only, like the other write routes of the app; a personal, wall or kiosk key is refused.</remarks>
[ApiController]
[Route("api/v1/me/terms")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeTermsController : ControllerBase
{
    private readonly ITermsService terms;

    public MeTermsController(ITermsService terms)
    {
        this.terms = terms;
    }

    /// <summary>Records the agreement; one that already agreed keeps the first date. 204 either way.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Accept(CancellationToken ct)
    {
        try
        {
            await terms.AcceptAsync(ct);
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
