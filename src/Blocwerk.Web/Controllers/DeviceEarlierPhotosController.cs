// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.EarlierPhotos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The photos a wall no longer shows, and their removal for good, for the companion app: through
/// <see cref="IEarlierPhotoService"/>, so the web's rules hold (wall admins only, never today's photo, not while an update or
/// a capture is at work).
/// </summary>
/// <remarks>
/// A linked device key only, never cached. A wall the caller is not a member of answers a bare 404, a member without the role
/// gets 403 <c>{ message }</c>, a refusal is a 400 <c>{ message }</c>. Removing a photo twice is no error, so a retry is harmless.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/earlier-photos")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceEarlierPhotosController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IEarlierPhotoService photos) : ControllerBase
{
    /// <summary>The wall's earlier photos, newest first, the removed ones included; admins only.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<EarlierPhotoResponse>>(StatusCodes.Status200OK)]
    public Task<IActionResult> List(Guid wallId, CancellationToken ct) =>
        AsAdminAsync(wallId, async () => (await photos.ListAsync(wallId, ct)).Select(EarlierPhotoResponse.Of).ToList(), ct);

    /// <summary>Removes one for good, with every copy on the server; admins only. One that is removed already is no error.</summary>
    [HttpDelete("{kind}/{id:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<EarlierPhotoRemoval>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Remove(Guid wallId, string kind, Guid id, CancellationToken ct) =>
        EarlierPhotoResponse.KindOf(kind) is { } known
            ? await AsAdminAsync(wallId, () => photos.RemoveAsync(wallId, known, id, ct), ct)
            : NotFound();

    private async Task<IActionResult> AsAdminAsync<T>(Guid wallId, Func<Task<T>> action, CancellationToken ct)
    {
        if (DeviceWallRefusal.UnlessAdmin(await CallerAsync(wallId, ct)) is { } refused)
        {
            return refused;
        }

        try
        {
            return Ok(await action());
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
