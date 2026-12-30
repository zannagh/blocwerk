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
/// A linked device key only, never cached. While the instance switch for public walls is off every route answers a bare
/// 404 (except to the owner of a wall still marked public, who reads the setting, and for what only takes access away), as
/// does a wall the caller is not a member of; a member who is not the owner reads the setting as not available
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
    /// <summary>Whether the caller may change the setting (the owner only), whether the wall is public, and what visitors see of the leaderboard.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<PublicWallResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid wallId, CancellationToken ct)
    {
        if (await CallerAsync(wallId, ct) is not { IsMember: true })
        {
            return NotFound();
        }

        var state = await publicWall.StateAsync(wallId, ct);
        return publicWalls.Enabled || state.Available ? Ok(Answer(state)) : NotFound();
    }

    /// <summary>Makes the wall public (every checklist point must be true) or private again; the owner only.</summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<PublicWallResponse>(StatusCodes.Status200OK)]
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

        var confirmed = new PublicWallChecklist(request.VisitorsSeeTheWall == true, request.PhotosLookedOver == true, request.SettersAgreed == true);
        return await ChangeAsync(
            wallId,
            () => isPublic ? publicWall.MakePublicAsync(wallId, confirmed, ct) : publicWall.MakePrivateAsync(wallId, ct),
            ct);
    }

    /// <summary>Shows the public wall's leaderboard to visitors, or hides it from them; the owner only.</summary>
    [HttpPut("leaderboard")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<PublicWallResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PutLeaderboard(Guid wallId, [FromBody] ShowLeaderboardRequest request, CancellationToken ct)
    {
        if (!publicWalls.Enabled && request.Shown != false)
        {
            return NotFound();
        }

        return request.Shown is { } shown
            ? await ChangeAsync(wallId, () => publicWall.ShowLeaderboardAsync(wallId, shown, ct), ct)
            : BadRequest(new ApiErrorResponse("shown must be true or false."));
    }

    private async Task<IActionResult> ChangeAsync(Guid wallId, Func<Task<bool>> change, CancellationToken ct)
    {
        if (DeviceWallRefusal.UnlessOwner(await CallerAsync(wallId, ct)) is { } refused)
        {
            return refused;
        }

        try
        {
            await change();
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

    private PublicWallResponse Answer(PublicWallState state) =>
        new(state.Available, state.IsPublicNow, publicWalls.Enabled, state.LeaderboardShown);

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
