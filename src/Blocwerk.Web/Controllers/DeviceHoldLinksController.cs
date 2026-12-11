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
/// The web's "link holds across panels" tool and its reminder for the companion app: linking two panels' holds as one
/// physical hold (<see cref="IWallPanelService.CreateHoldLinkAsync"/>), breaking a link
/// (<see cref="IWallPanelService.DeleteHoldLinkAsync"/>), "Finalize links" and "Show the reminder again"
/// (<see cref="IWallPanelService.SetHoldLinksFinalizedAsync"/>), and the wall setting "Panel that wins for linked holds"
/// (<see cref="ILinkedHoldWinnerService"/>). The services decide, with their own guards.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Links and finalizing are for the hold editors (owner, admins, moderators), the
/// winner panel for admins, as on the web. A wall the caller is not a member of answers a bare 404, as an unknown wall; a
/// member without the role gets 403 <c>{ message }</c>. The link writes answer the wall's links as
/// <c>GET …/hold-links</c> does for an editor, so the app needs no second read.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceHoldLinksController(
    IWallPanelService panels,
    ILinkedHoldWinnerService winners,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<DeviceHoldLinksController> logger) : ControllerBase
{
    /// <summary>The refusal for a member who may not link holds.</summary>
    public const string EditorsOnly = "Only the wall's admins and moderators can link holds.";

    /// <summary>The service's refusals of a pair that cannot be linked, answered as 400.</summary>
    private static readonly HashSet<string> BadPair =
    [
        WallPanelService.LinkSelfMessage,
        WallPanelService.LinkHoldMissingMessage,
        WallPanelService.LinkSamePanelMessage,
    ];

    /// <summary>
    /// Links two holds of two panels as one physical hold, as the tool's "Link hold". Linking a pair that is linked
    /// already changes nothing. 400 for a hold linked to itself, a hold not on this wall or two holds of one panel;
    /// 409 when either hold already has a link to the other one's panel (break that one first).
    /// </summary>
    [HttpPost("hold-links")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<WallHoldLinksResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Link(Guid wallId, [FromBody] DeviceHoldLinkRequest? body, CancellationToken ct)
    {
        if (body is null || body.HoldAId == Guid.Empty || body.HoldBId == Guid.Empty)
        {
            return BadRequest(new ApiErrorResponse("Send { holdAId, holdBId }."));
        }

        return await EditAsync(wallId, () => panels.CreateHoldLinkAsync(wallId, body.HoldAId, body.HoldBId), ct);
    }

    /// <summary>Breaks the link between two holds, either order, as the tool's "Break link". No such link is done already.</summary>
    [HttpDelete("hold-links/{holdAId:guid}/{holdBId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<WallHoldLinksResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Unlink(Guid wallId, Guid holdAId, Guid holdBId, CancellationToken ct) =>
        EditAsync(wallId, () => panels.DeleteHoldLinkAsync(wallId, holdAId, holdBId), ct);

    /// <summary>
    /// "Finalize links" (true): the reminder is hidden until the wall's next generation. "Show the reminder again" (false).
    /// Absolute, so a retry sets the same state again.
    /// </summary>
    [HttpPut("hold-links/finalized")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<WallHoldLinksResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetFinalized(Guid wallId, [FromBody] DeviceHoldLinksFinalizedRequest? body, CancellationToken ct)
    {
        if (body?.Finalized is not { } finalized)
        {
            return BadRequest(new ApiErrorResponse("Send { finalized: true } or { finalized: false }."));
        }

        return await EditAsync(wallId, () => panels.SetHoldLinksFinalizedAsync(wallId, finalized, ct), ct);
    }

    /// <summary>The wall setting "Panel that wins for linked holds", with the panels to choose from. Wall admins.</summary>
    [HttpGet("linked-hold-winner")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceLinkedHoldWinner>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetWinner(Guid wallId, CancellationToken ct)
    {
        if (DeviceWallRefusal.UnlessAdmin(await CallerAsync(wallId, ct)) is { } refused)
        {
            return refused;
        }

        return await RunAsync(wallId, DeviceWallRefusal.AdminsOnly, async () => Ok(DeviceLinkedHoldWinner.From(await winners.GetAsync(wallId, ct))));
    }

    /// <summary>
    /// Stores the winning panel; <c>{ panel: null }</c> goes back to the default (the centre panel). Changes no hold:
    /// it applies the next time linked holds are brought in line. 400 for a cell no live panel is at.
    /// </summary>
    [HttpPut("linked-hold-winner")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceLinkedHoldWinner>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetWinner(Guid wallId, [FromBody] DeviceLinkedHoldWinnerRequest? body, CancellationToken ct)
    {
        // A body without "panel" (an empty one, a misspelled key) must not reset the setting by accident.
        if (body is not { HasPanel: true })
        {
            return BadRequest(new ApiErrorResponse(DeviceLinkedHoldWinnerRequest.Shape));
        }

        if (DeviceWallRefusal.UnlessAdmin(await CallerAsync(wallId, ct)) is { } refused)
        {
            return refused;
        }

        return await RunAsync(wallId, DeviceWallRefusal.AdminsOnly, async () =>
        {
            await winners.SetAsync(wallId, body.Panel is { } p ? (p.Col, p.Row) : null, ct);
            return Ok(DeviceLinkedHoldWinner.From(await winners.GetAsync(wallId, ct)));
        });
    }

    /// <summary>Runs a link write for a hold editor, then answers the wall's links as the editor's read does.</summary>
    private async Task<IActionResult> EditAsync(Guid wallId, Func<Task> write, CancellationToken ct)
    {
        var caller = await CallerAsync(wallId, ct);
        if (caller is not { IsMember: true })
        {
            return NotFound();
        }

        if (!caller.CanEditHolds)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, EditorsOnly);
        }

        return await RunAsync(wallId, EditorsOnly, async () =>
        {
            await write();
            return Ok(await WallHoldLinkCount.ReadAsync(panels, contexts, wallId, ct));
        });
    }

    /// <summary>Runs a service call; its domain refusals answer as the web's rules say, anything else is a logged 500.</summary>
    private async Task<IActionResult> RunAsync(Guid wallId, string forbidden, Func<Task<IActionResult>> call)
    {
        try
        {
            return await call();
        }
        catch (InvalidOperationException ex) when (BadPair.Contains(ex.Message))
        {
            return BadRequest(new ApiErrorResponse(ex.Message));
        }
        catch (UserFacingException ex) when (ex.Message == WallPanelService.LinkClashMessage)
        {
            return Conflict(new ApiErrorResponse(ex.Message));
        }
        catch (UnauthorizedAccessException)
        {
            // The guards phrase their refusals with raw ids; the role changed since the caller was read.
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, forbidden);
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } refused)
        {
            return refused;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Hold link write on wall {WallId} failed", wallId);
            return DeviceWallRefusal.Refused(StatusCodes.Status500InternalServerError, UserFacingException.GenericMessage);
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
