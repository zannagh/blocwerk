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
    /// <summary>The pending suggestions, closest first; empty when the wall has no 3D model.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceHoldLinkSuggestions>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> List(Guid wallId, CancellationToken ct) =>
        RunAsync(wallId, () => Task.CompletedTask, ct);

    /// <summary>Links the two holds as one physical hold and drops the suggestion.</summary>
    [HttpPost("link")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceHoldLinkSuggestions>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Link(Guid wallId, [FromBody] DeviceHoldLinkRequest? body, CancellationToken ct) =>
        body is null || body.HoldAId == Guid.Empty || body.HoldBId == Guid.Empty
            ? Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { holdAId, holdBId }.")))
            : RunAsync(wallId, () => suggestions.LinkAsync(wallId, body.HoldAId, body.HoldBId, ct), ct);

    /// <summary>"Not the same": the pair is not suggested again.</summary>
    [HttpPost("reject")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceHoldLinkSuggestions>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Reject(Guid wallId, [FromBody] DeviceHoldLinkRequest? body, CancellationToken ct) =>
        body is null || body.HoldAId == Guid.Empty || body.HoldBId == Guid.Empty
            ? Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { holdAId, holdBId }.")))
            : RunAsync(wallId, () => suggestions.RejectAsync(wallId, body.HoldAId, body.HoldBId, ct), ct);

    /// <summary>For a wall admin: runs the write, then answers the suggestions still pending.</summary>
    private async Task<IActionResult> RunAsync(Guid wallId, Func<Task> write, CancellationToken ct)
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

        if (DeviceWallRefusal.UnlessAdmin(caller) is { } refused)
        {
            return refused;
        }

        try
        {
            await write();
            return Ok(new DeviceHoldLinkSuggestions(await suggestions.ListAsync(wallId, ct)));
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
            logger.LogError(ex, "Hold link suggestions on wall {WallId} failed", wallId);
            return DeviceWallRefusal.Refused(StatusCodes.Status500InternalServerError, UserFacingException.GenericMessage);
        }
    }
}
