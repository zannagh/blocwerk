// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Access;
using Blocwerk.Core.Allowances;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// How many walls of their own the caller may have, and asking for one more, for the companion app
/// (<see cref="IWallAllowanceService"/>). Deciding a request has no route here.
/// </summary>
/// <remarks>A linked device key only, never cached. Reads take the key's sync limit, writes its write limit.</remarks>
[ApiController]
[Route("api/v1/walls")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceWallAllowanceController(IWallAllowanceService allowances) : ControllerBase
{
    private const string AccountRefused = "This account can't ask for walls.";

    /// <summary>How many walls of their own the caller has and may have, and their newest request for one more.</summary>
    [HttpGet("allowance")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceWallAllowance>(StatusCodes.Status200OK)]
    public Task<IActionResult> Mine(CancellationToken ct) =>
        RunAsync(async () => Ok(DeviceWallAllowance.From(await allowances.MineAsync(ct))));

    /// <summary>Asks for one more wall of their own; an app admin decides.</summary>
    [HttpPost("requests")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceWallRequest>(StatusCodes.Status201Created)]
    public Task<IActionResult> Ask([FromBody] DeviceWallRequestBody? body) =>

        // Not the request's token: a phone that goes away after the save must not keep the request from the app admins.
        RunAsync(async () => StatusCode(StatusCodes.Status201Created, DeviceWallRequest.From(await allowances.AskAsync(body?.Reason, CancellationToken.None))));

    private static async Task<IActionResult> RunAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (TermsNotAcceptedException ex)
        {
            return new ObjectResult(new ApiErrorResponse(ex.Message, TermsNotAcceptedException.Code)) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, ex is KioskRestrictedException ? ex.Message : AccountRefused);
        }
        catch (UserFacingException ex)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, ex.Message);
        }
    }
}
