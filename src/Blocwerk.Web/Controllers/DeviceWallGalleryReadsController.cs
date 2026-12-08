// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The web gallery's full list for the companion app, from the page's own call (<see cref="IWallImageService.GetGalleryAsync"/>):
/// the uploaded snapshots plus the wall's current photo and the photos earlier wall resets retired ("Current photo" and
/// "Earlier photo" on the web). The wall's <c>gallery</c> document only carries the uploads.
/// </summary>
/// <remarks>
/// A linked device key only, members of the wall only (guests included, as on the web; a bare 404 for anyone else and
/// for an unknown wall), counted in the key's sync bucket, never cached. Every item's bytes are read through the wall's
/// content-addressed asset route (<c>url</c>), which serves all three sources.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/gallery")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeySyncRateLimit]
[Produces("application/json")]
public sealed class DeviceWallGalleryReadsController(
    IWallImageService images,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>The largest page the list answers.</summary>
    public const int MaxTake = 50;

    /// <summary>The gallery, newest capture first, paged like the web's "Load more".</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DeviceGalleryItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<DeviceGalleryItem>>> List(
        Guid wallId, [FromQuery] int skip = 0, [FromQuery] int take = 24, CancellationToken ct = default)
    {
        try
        {
            if (await WallCaller.ReadAsync(contexts, currentUser, wallId, ct) is not { IsMember: true })
            {
                return NotFound();
            }
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }

        var items = await images.GetGalleryAsync(wallId, Math.Max(0, skip), Math.Clamp(take, 1, MaxTake), ct);
        return Ok(items.Select(i => DeviceGalleryItem.From(i)).ToList());
    }
}
