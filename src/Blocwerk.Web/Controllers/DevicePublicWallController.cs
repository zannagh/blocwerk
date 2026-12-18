// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The wall's "public" setting for the companion app, through <see cref="IPublicWallService"/>, so the web's rules hold:
/// only the owner changes it (not another admin), going public needs every point of the checklist, and the demo wall is
/// closed.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. While the instance switch for public walls is off both routes answer a bare
/// 404 (except the owner's <c>isPublic: false</c>, which only takes access away), as does a wall the caller is not a member of; a member who is not the owner reads the setting as not available
/// and gets 403 on a change. Refusals are <c>{ message }</c>. The write sets an absolute value, so a retry is harmless.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/public")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DevicePublicWallController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IPublicWallService publicWall,
    PublicWallsSwitch publicWalls) : ControllerBase
{
    /// <summary>Whether the caller may change the setting (the owner only) and whether the wall is public.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    public async Task<IActionResult> Get(Guid wallId, CancellationToken ct)
    {
        if (!publicWalls.Enabled || await CallerAsync(wallId, ct) is not { IsMember: true })
        {
            return NotFound();
        }

        return Ok(Answer(await publicWall.StateAsync(wallId, ct)));
    }

    /// <summary>Makes the wall public (every checklist point must be true) or private again; the owner only.</summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    public async Task<IActionResult> Put(Guid wallId, [FromBody] SetPublicWallRequest request, CancellationToken ct)
    {
        // Switched off, the one thing left is making a wall private that was flagged before.
        if (!publicWalls.Enabled && request.MakePublic != false)
        {
            return NotFound();
        }

        if (request.MakePublic is not { } isPublic)
        {
            return BadRequest(new ApiErrorResponse("isPublic must be true or false."));
        }

        if (DeviceWallRefusal.UnlessOwner(await CallerAsync(wallId, ct)) is { } refused)
        {
            return refused;
        }

        try
        {
            if (isPublic)
            {
                await publicWall.MakePublicAsync(
                    wallId,
                    new PublicWallChecklist(request.VisitorsSeeTheWall == true, request.PhotosLookedOver == true, request.SettersAgreed == true),
                    ct);
            }
            else
            {
                await publicWall.MakePrivateAsync(wallId, ct);
            }

            return Ok(Answer(await publicWall.StateAsync(wallId, ct)));
        }
        catch (UnauthorizedAccessException)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, DeviceWallRefusal.OwnerOnly);
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } refusal)
        {
            return refusal;
        }
    }

    private static PublicWallResponse Answer(PublicWallState state) => new(state.Available, state.IsPublicNow);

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
