// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// One runner's own settings from the web's runner row, through the row's calls on <see cref="IGpuRunnerService"/>:
/// revoke it (its owner or an administrator of the installation), offer it to other walls (installation administrators),
/// and the walls of its owner it serves (the owner).
/// </summary>
/// <remarks>
/// A linked device key only, per-key write limit for the changes, never cached. The service decides who may: a caller
/// without the right gets 403 <c>{ message }</c>, an unknown runner 404 <c>{ message }</c>.
/// </remarks>
[ApiController]
[Route("api/v1/runners/{runnerId:guid}")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceRunnersController(IGpuRunnerService runners) : ControllerBase
{
    /// <summary>The refusal for a runner the service does not know.</summary>
    public const string NotFoundMessage = "Runner not found";

    /// <summary>Revokes the runner: its key stops working at once and its job is queued again. 204.</summary>
    [HttpDelete]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Revoke(Guid runnerId) =>
        ChangeAsync(() => runners.RevokeAsync(runnerId));

    /// <summary>"Other walls can use this runner" (installation administrators; off drops the walls' approvals). 204.</summary>
    [HttpPut("shared")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> SetShared(Guid runnerId, [FromBody] DeviceRunnerFlagRequest? body) =>
        body?.Value is { } shared
            ? ChangeAsync(() => runners.SetSharedAsync(runnerId, shared))
            : Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { value: true } or { value: false }.")));

    /// <summary>The walls the runner's owner administers, and which of them it serves.</summary>
    [HttpGet("walls")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<GpuRunnerWallChoice>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<GpuRunnerWallChoice>>> Walls(Guid runnerId)
    {
        try
        {
            return Ok(await runners.GetWallChoicesAsync(runnerId));
        }
        catch (Exception ex) when (Refusal(ex) is not null)
        {
            return Refusal(ex)!;
        }
    }

    /// <summary>Adds or removes one of the owner's walls; answers the walls as <c>GET …/walls</c>.</summary>
    [HttpPut("walls/{wallId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<IReadOnlyList<GpuRunnerWallChoice>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<GpuRunnerWallChoice>>> SetServesWall(
        Guid runnerId, Guid wallId, [FromBody] DeviceRunnerFlagRequest? body)
    {
        if (body?.Value is not { } serves)
        {
            return BadRequest(new ApiErrorResponse("Send { value: true } to serve the wall, false to stop."));
        }

        try
        {
            await runners.SetServesWallAsync(runnerId, wallId, serves);
            return Ok(await runners.GetWallChoicesAsync(runnerId));
        }
        catch (Exception ex) when (Refusal(ex) is not null)
        {
            return Refusal(ex)!;
        }
    }

    /// <summary>The service's refusal as <c>{ message }</c>; null for an unexpected failure.</summary>
    internal static ObjectResult? Refusal(Exception ex) => ex switch
    {
        UserFacingException { Message: NotFoundMessage } => DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, NotFoundMessage),
        ApiKeySessionRestrictedException or UnauthorizedAccessException or KioskRestrictedException =>
            DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, "You may not change this runner."),
        UserFacingException user => DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, user.Message),
        _ => null,
    };

    private async Task<IActionResult> ChangeAsync(Func<Task> change)
    {
        try
        {
            await change();
            return NoContent();
        }
        catch (Exception ex) when (Refusal(ex) is not null)
        {
            return Refusal(ex)!;
        }
    }
}
