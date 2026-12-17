// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Jobs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// <c>GET /api/v1/walls/{wallId}/progress</c> for the companion app: the wall's background jobs (hold search and outlines
/// of its photos, scan processing, 3D training and the rest) as the web's job list reads them
/// (<see cref="IJobProgressService"/>), the running ones and those that ended within the last hour.
/// </summary>
/// <remarks>
/// A linked device key only, counted in the key's sync bucket, never cached. The wall's admins and its owner only: a
/// stranger gets a bare 404 as for an unknown wall, a member without the role a 403 <c>{ message }</c>, a kiosk a 403.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/progress")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeySyncRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceWallProgressController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IJobProgressService jobs) : ControllerBase
{
    /// <summary>How far back ended jobs are listed.</summary>
    public static readonly TimeSpan Recent = TimeSpan.FromHours(1);

    /// <summary>The wall's running jobs and those that ended within the last hour.</summary>
    [HttpGet]
    [ProducesResponseType<JobProgressSnapshot>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid wallId, CancellationToken ct)
    {
        try
        {
            var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
            return DeviceWallRefusal.UnlessAdmin(caller) ?? Ok(await jobs.ListAsync(wallId, Recent, ct));
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is not null)
        {
            return DeviceWallRefusal.FromService(ex)!;
        }
    }
}
