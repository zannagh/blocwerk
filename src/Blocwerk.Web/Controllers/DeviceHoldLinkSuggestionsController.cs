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
/// The web wall page's hint "holds seem to appear on two photos without a link" for the companion app: the pending
/// suggestions (<see cref="IHoldLinkSuggestionService.ListAsync"/>), "Link" (<see cref="IHoldLinkSuggestionService.LinkAsync"/>,
/// the normal cross-panel link) and "Not the same" (<see cref="IHoldLinkSuggestionService.RejectAsync"/>, remembered).
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Wall admins, as on the web; a member without the role gets 403
/// <c>{ message }</c>, anyone else a bare 404. A suggestion that went out of date answers 409 <c>{ message }</c>. The writes
/// answer the suggestions still pending.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/hold-link-suggestions")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceHoldLinkSuggestionsController(
    IHoldLinkSuggestionService suggestions,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<DeviceHoldLinkSuggestionsController> logger) : ControllerBase
{
    /// <summary>The refusal of a body without two different holds.</summary>
    public const string PairShape = "Send { holdAId, holdBId }: two different holds.";

    /// <summary>The pending suggestions, closest first; empty when the wall has no 3D model.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceHoldLinkSuggestions>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(Guid wallId, CancellationToken ct)
    {
        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        return await ListAsync(wallId, afterWrite: false, ct);
    }

    /// <summary>
    /// Links the two holds as one physical hold and drops the suggestion. Answers the suggestions still pending, or 204 when
    /// the link was made but the list could not be read afterwards (read it again).
    /// </summary>
    [HttpPost("link")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceHoldLinkSuggestions>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Link(Guid wallId, [FromBody] DeviceHoldLinkRequest? body, CancellationToken ct) =>
        WriteAsync(wallId, body, pair => suggestions.LinkAsync(wallId, pair.HoldAId, pair.HoldBId, ct), ct);

    /// <summary>"Not the same": the pair is not suggested again. Answers as Link does.</summary>
    [HttpPost("reject")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceHoldLinkSuggestions>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Reject(Guid wallId, [FromBody] DeviceHoldLinkRequest? body, CancellationToken ct) =>
        WriteAsync(wallId, body, pair => suggestions.RejectAsync(wallId, pair.HoldAId, pair.HoldBId, ct), ct);

    /// <summary>For a wall admin and two different holds: the write, then, on its own, the suggestions still pending.</summary>
    private async Task<IActionResult> WriteAsync(
        Guid wallId, DeviceHoldLinkRequest? body, Func<DeviceHoldLinkRequest, Task> write, CancellationToken ct)
    {
        if (body is null || body.HoldAId == Guid.Empty || body.HoldBId == Guid.Empty || body.HoldAId == body.HoldBId)
        {
            return BadRequest(new ApiErrorResponse(PairShape));
        }

        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        try
        {
            await write(body);
        }
        catch (UserFacingException ex)
        {
            // Out of date, already linked, or the holds are gone: the list changed under the caller.
            return Conflict(new ApiErrorResponse(ex.Message));
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } serviceRefusal)
        {
            return serviceRefusal;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Answering a hold link suggestion on wall {WallId} failed", wallId);
            return DeviceWallRefusal.Refused(StatusCodes.Status500InternalServerError, UserFacingException.GenericMessage);
        }

        return await ListAsync(wallId, afterWrite: true, ct);
    }

    /// <summary>The pending suggestions; after a write that succeeded, a failed read is 204 (done, read again), not 500.</summary>
    private async Task<IActionResult> ListAsync(Guid wallId, bool afterWrite, CancellationToken ct)
    {
        try
        {
            return Ok(new DeviceHoldLinkSuggestions(await suggestions.ListAsync(wallId, ct)));
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } serviceRefusal && !afterWrite)
        {
            return serviceRefusal;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Listing the hold link suggestions of wall {WallId} failed", wallId);
            return afterWrite
                ? NoContent()
                : DeviceWallRefusal.Refused(StatusCodes.Status500InternalServerError, UserFacingException.GenericMessage);
        }
    }

    /// <summary>404 for anyone who is not on the wall, 403 for a member who is not an admin; null for an admin.</summary>
    private async Task<IActionResult?> RefusalAsync(Guid wallId, CancellationToken ct)
    {
        WallCaller? caller;
        try
        {
            caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        }
        catch (UnauthorizedAccessException)
        {
            caller = null;
        }

        return DeviceWallRefusal.UnlessAdmin(caller);
    }
}
