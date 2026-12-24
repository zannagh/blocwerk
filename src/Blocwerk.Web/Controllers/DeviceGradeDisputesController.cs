// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Grades;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Which grades of a wall's boulders are disputed, for the mark in the companion app's lists
/// (<see cref="IGradeDisputeReader"/>).
/// </summary>
/// <remarks>
/// A linked device key only, members of the wall only (a bare 404 for anyone else), counted in the key's sync bucket,
/// never cached. A read-only guest is answered an empty list, the same as on a wall where nothing is disputed.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/grade-disputes")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeySyncRateLimit]
[Produces("application/json")]
public sealed class DeviceGradeDisputesController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IGradeDisputeReader disputes) : ControllerBase
{
    /// <summary>The disputed grades of the wall.</summary>
    [HttpGet]
    [ProducesResponseType<DeviceGradeDisputes>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid wallId, CancellationToken ct)
    {
        WallCaller? caller;
        try
        {
            caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }

        if (caller is not { IsMember: true })
        {
            return NotFound();
        }

        var found = await disputes.ForWallAsync(wallId, ct);
        return Ok(new DeviceGradeDisputes(found.Select(d => new DeviceGradeDispute(d.BoulderId, d.Lap, d.CountsAs)).ToList()));
    }
}
