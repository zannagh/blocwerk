// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The wall settings page's hold types for the companion app, through <see cref="IWallHoldTypeService"/>, so the web's
/// rules hold: add, rename, hide and bring back, never delete.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. A wall the caller is not a member of answers a bare 404, a member without the
/// role a 403 <c>{ message }</c>, a kiosk a 403. Every answer is the whole catalog. A name the wall has already is refused,
/// so an add repeated after a lost answer never makes a second one.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/hold-types")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceWallHoldTypesController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IKioskContext kiosk,
    IWallHoldTypeService holdTypes) : ControllerBase
{
    /// <summary>The wall's hold types, hidden ones included; admins only.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceWallCatalogResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid wallId, CancellationToken ct) =>
        AsAdminAsync(wallId, () => CatalogAsync(wallId), ct);

    /// <summary>Adds a hold type of the wall's own; admins only.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceWallCatalogResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Post(Guid wallId, [FromBody] DeviceWallCatalogAdd request, CancellationToken ct) =>
        AsAdminAsync(
            wallId,
            async () =>
            {
                await holdTypes.AddAsync(wallId, request.Name ?? string.Empty);
                return await CatalogAsync(wallId);
            },
            ct);

    /// <summary>Renames, hides or brings back a hold type of the wall's own; only what is sent changes. Admins only.</summary>
    [HttpPut("{flag:int}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceWallCatalogResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Put(Guid wallId, int flag, [FromBody] DeviceWallCatalogChange request, CancellationToken ct) =>
        AsAdminAsync(wallId, () => ChangeAsync(wallId, (BoulderHoldType)flag, request), ct);

    private Task<IActionResult> AsAdminAsync(Guid wallId, Func<Task<IActionResult>> action, CancellationToken ct) =>
        DeviceWallCatalogCall.AsAdminAsync(contexts, currentUser, kiosk, wallId, action, ct);

    private async Task<IActionResult> ChangeAsync(Guid wallId, BoulderHoldType holdType, DeviceWallCatalogChange change)
    {
        if ((await holdTypes.GetCatalogAsync(wallId)).Find(holdType) is null)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Hold type not found");
        }

        // The name first: a refused one leaves the whole change undone.
        if (change.Name is { } name)
        {
            await holdTypes.RenameAsync(wallId, holdType, name);
        }

        if (change.Hidden is { } hidden)
        {
            await holdTypes.SetHiddenAsync(wallId, holdType, hidden);
        }

        return await CatalogAsync(wallId);
    }

    private async Task<IActionResult> CatalogAsync(Guid wallId)
    {
        var catalog = await holdTypes.GetCatalogAsync(wallId);
        var entries = catalog.Definitions.Select(d => new DeviceWallCatalogEntry(
            (int)d.Value,
            d.Label,
            catalog.Own.Any(o => o.Flag == d.Value && o.Hidden),
            BoulderHoldTypes.IsCustom(d.Value)));
        return Ok(new DeviceWallCatalogResponse(entries.ToList(), BoulderHoldTypes.MaxCustom - catalog.Own.Count));
    }
}
