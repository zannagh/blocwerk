// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// "Undo the last update" for the companion app, through <see cref="IWallUndoService"/>, so the web's rules hold: the latest
/// update only, for a limited time, and never when the wall changed since the person read what the undo does.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. A wall the caller is not a member of answers a bare 404, a member without the role
/// gets 403 <c>{ message }</c>, and an undo that is not possible (any more) a 409 with the reason. The write names the update
/// and the state it was read in, so a retry never undoes another one.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/update-undo")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceUpdateUndoController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IWallUndoService undo) : ControllerBase
{
    /// <summary>What an undo would do, why it is not possible, or that there is nothing to undo; admins only.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<UpdateUndoResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid wallId, CancellationToken ct) =>
        AsAdminAsync(wallId, async () => Ok(await ReadAsync(wallId, ct)), ct);

    /// <summary>Undoes the update as it was read; admins only.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Post(Guid wallId, [FromBody] UndoUpdateRequest request, CancellationToken ct) =>
        AsAdminAsync(
            wallId,
            async () =>
            {
                if (request is not { RecordId: { } recordId, Version: { Length: > 0 } version })
                {
                    return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "recordId and version are required.");
                }

                await undo.UndoAsync(wallId, recordId, version, ct);
                return NoContent();
            },
            ct);

    private async Task<UpdateUndoResponse> ReadAsync(Guid wallId, CancellationToken ct)
    {
        try
        {
            return new UpdateUndoResponse(await undo.PreviewAsync(wallId, ct) is { } preview ? UpdateUndoOffer.Of(preview) : null, null);
        }
        catch (UserFacingException ex)
        {
            return new UpdateUndoResponse(null, ex.Message);
        }
    }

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
        catch (UserFacingException ex)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status409Conflict, ex.Message);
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
