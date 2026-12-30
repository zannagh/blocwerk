// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// "Empty this wall and start again" for the companion app, through <see cref="IWallScanProcessService"/>, so the web's rules
/// hold: only while the wall's first scan is all it has, and nothing that is not the scan's would be lost.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. A wall the caller is not a member of answers a bare 404, a member without the role
/// gets 403 <c>{ message }</c>, and a wall that cannot start again (any more) a 409 with the reason. The write names the scan it
/// takes back, so it never empties a wall that another scan made. The same scan can make the wall anew, so a client reads the
/// offer again instead of repeating the write by itself.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/start-again")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceStartAgainController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IWallScanProcessService scans) : ControllerBase
{
    /// <summary>What starting again would take back, or that it is not offered; admins only.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<StartAgainResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid wallId, CancellationToken ct) =>
        AsAdminAsync(wallId, async () => Ok(new StartAgainResponse(await scans.GetStartAgainAsync(wallId, ct))), ct);

    /// <summary>Empties the wall: what its first scan brought goes, for good. Admins only.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Post(Guid wallId, [FromBody] StartAgainRequest request, CancellationToken ct) =>
        AsAdminAsync(
            wallId,
            async () =>
            {
                if (request.ScanId is not { } scanId)
                {
                    return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "scanId is required.");
                }

                await scans.StartAgainAsync(wallId, scanId, ct);
                return NoContent();
            },
            ct);

    private async Task<IActionResult> AsAdminAsync(Guid wallId, Func<Task<IActionResult>> action, CancellationToken ct)
    {
        if (DeviceWallRefusal.UnlessAdmin(await CallerAsync(wallId, ct)) is { } refused)
        {
            return refused;
        }

        try
        {
            return await action();
        }
        catch (ScanUploadException ex)
        {
            return DeviceWallRefusal.Refused(ex.StatusCode, ex.Message);
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } refusal)
        {
            return refusal;
        }
    }

    private async Task<WallCaller?> CallerAsync(Guid wallId, CancellationToken ct)
    {
        try
        {
            return await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
