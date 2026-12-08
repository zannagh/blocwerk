// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Runners;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The wall page's "3D runners" card for the companion app, through the card's own calls on <see cref="IGpuRunnerService"/>:
/// the runners that can serve the wall with their state and job, the wall's GPU jobs, and approving or withdrawing another
/// admin's shared runner for the wall. The runner's own settings (revoke, sharing, the walls it serves) are
/// <see cref="DeviceRunnersController"/>. Creating a runner is not here on purpose: it mints a runner key that would outlive
/// revoking the phone's device key, so runners are created on the web only.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Members only: anyone else (and an unknown wall) gets a bare 404, a member who
/// does not administer the wall 403 <c>{ message }</c>, as the service refuses them (the web shows the card to admins).
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/runners")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceWallRunnersController(
    IGpuRunnerService runners,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>The card: whether runners are on, the runners that can serve the wall, and the wall's GPU jobs.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceRunnersResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<DeviceRunnersResponse>> List(Guid wallId, CancellationToken ct) =>
        ForMemberAsync<DeviceRunnersResponse>(wallId, ct, async () =>
            new DeviceRunnersResponse(
                runners.Enabled,
                runners.CanChangeRunners,
                await runners.ListForWallAsync(wallId),
                await runners.ListJobsForWallAsync(wallId)));

    /// <summary>Approves (or withdraws) another admin's shared runner for this wall; the wall's photos then go to it.</summary>
    [HttpPut("{runnerId:guid}/approval")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetApproval(Guid wallId, Guid runnerId, [FromBody] DeviceRunnerFlagRequest? body, CancellationToken ct)
    {
        if (body?.Value is not { } approve)
        {
            return BadRequest(new ApiErrorResponse("Send { value: true } to approve the runner for this wall, false to withdraw it."));
        }

        var result = await ForMemberAsync(wallId, ct, async () =>
        {
            await runners.SetRunnerApprovalAsync(wallId, runnerId, approve);
            return true;
        });
        return result.Result is OkObjectResult ? NoContent() : result.Result!;
    }

    /// <summary>
    /// Runs <paramref name="call"/> for a member of the wall: 404 for anyone else, and the service's own refusal (403 for
    /// a member without the right, 400 for a refused change) as <c>{ message }</c>.
    /// </summary>
    private async Task<ActionResult<T>> ForMemberAsync<T>(Guid wallId, CancellationToken ct, Func<Task<T>> call)
    {
        if (await WallCaller.ReadAsync(contexts, currentUser, wallId, ct) is not { IsMember: true })
        {
            return NotFound();
        }

        try
        {
            return Ok(await call());
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is not null)
        {
            return (ActionResult)DeviceWallRefusal.FromService(ex)!;
        }
    }
}
