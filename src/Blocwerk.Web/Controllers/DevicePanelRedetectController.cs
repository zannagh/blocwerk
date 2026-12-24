// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Redetect;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The hold editor's "Re-detect" for the companion app. Starting a plan answers 202 with its id at once and runs the
/// detector in the background (<see cref="RedetectPlanRunner"/>); the app polls the plan until it is ready (with its
/// proposals) or failed, then applies the accepted proposals through <see cref="IPanelRedetectService.ApplyAsync"/> (the
/// decisions are worked out again against the holds as they are then; stale ones are named), or discards it. No request
/// waits for the detector.
/// </summary>
/// <remarks>
/// A linked device key only, never cached, per-key write limit. The hold editors (owner, admins, moderators), as on the
/// web: anyone who is not a member (and an unknown wall) gets a bare 404, a member without the role 403 <c>{ message }</c>;
/// the service's own refusals (re-detect turned off, merges for a non-admin) come back as the failed state's message or
/// the apply's 400. A plan is only its starter's, for its panel.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/panels/{panelId:guid}/redetect")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DevicePanelRedetectController(
    IPanelRedetectService redetect,
    RedetectPlanRunner runner,
    RedetectPlanStore plans,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    BlocwerkSettings settings) : ControllerBase
{
    /// <summary>The refusal for a member who may not edit holds.</summary>
    public const string EditorsOnly = "Only the wall's admins and moderators can edit holds.";

    /// <summary>The answer for a plan that is not (or no longer) kept.</summary>
    public const string PlanGone = "That re-detect plan is gone (applied, discarded, expired or the server restarted). Re-detect again.";

    /// <summary>The answer while the server runs as many re-detects as it takes.</summary>
    public const string Busy = "The server is running as many re-detects as it can. Try again in a minute.";

    /// <summary>The answer for a panel that is not one of the wall's.</summary>
    public const string PanelGone = "That panel is not one of this wall's.";

    /// <summary>The answer for an apply without its accepted keys.</summary>
    public const string AcceptedRequired = "Name the accepted proposals in 'accepted' (an empty list applies nothing).";

    /// <summary>The answer for an apply before the plan is ready.</summary>
    public const string NotReady = "That re-detect plan is not ready (still running, or it failed). Poll it first.";

    /// <summary>Whether re-detect is switched on for this installation, so an editor offers it only where it runs.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceRedetectAvailableResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Available(Guid wallId, Guid panelId, CancellationToken ct)
    {
        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        return await IsPanelOfAsync(wallId, panelId, ct)
            ? Ok(new DeviceRedetectAvailableResponse(settings.HoldDetection.RedetectEnabled))
            : NotFound(new ApiErrorResponse(PanelGone));
    }

    /// <summary>
    /// Starts a plan in the background and answers 202 with its id at once; poll <c>GET …/redetect/{planId}</c>. A plan the
    /// caller started for this panel before is cancelled and this one takes its place. 404 for a panel that is not the
    /// wall's; 429 while the server's re-detects, or the caller's (one running, one waiting), are all taken.
    /// </summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceRedetectStateResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Start(Guid wallId, Guid panelId, CancellationToken ct)
    {
        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        if (!await IsPanelOfAsync(wallId, panelId, ct))
        {
            return NotFound(new ApiErrorResponse(PanelGone));
        }

        if (runner.Start(await currentUser.GetCurrentUserAsync(), wallId, panelId) is not { } started)
        {
            Response.Headers.RetryAfter = "60";
            return StatusCode(StatusCodes.Status429TooManyRequests, new ApiErrorResponse(Busy));
        }

        var (planId, entry) = started;
        return AcceptedAtAction(nameof(Get), new { wallId, panelId, planId }, DeviceRedetectStateResponse.From(planId, entry));
    }

    /// <summary>The plan's state: Running, Ready (with its proposals and detections) or Failed (with why).</summary>
    [HttpGet("{planId:guid}")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceRedetectStateResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid wallId, Guid panelId, Guid planId, CancellationToken ct)
    {
        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        var user = await currentUser.GetCurrentUserAsync();
        return plans.Find(planId, user.Id, wallId, panelId) is { } entry
            ? Ok(DeviceRedetectStateResponse.From(planId, entry))
            : NotFound(new ApiErrorResponse(PlanGone));
    }

    /// <summary>
    /// Applies the accepted proposals of a ready plan (their keys, required: 400 without them) and forgets the plan.
    /// Answers what was done; a proposal whose holds changed since is skipped and named in <c>stale</c>. 404 when the panel
    /// is gone, 409 while another update holds the wall's holds or when the panel's photo was removed or replaced since.
    /// </summary>
    [HttpPost("{planId:guid}/apply")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<PanelRedetectSummary>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Apply(
        Guid wallId, Guid panelId, Guid planId, [FromBody] DeviceRedetectApplyRequest? body, CancellationToken ct)
    {
        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        if (body?.Accepted is not { } keys)
        {
            return BadRequest(new ApiErrorResponse(AcceptedRequired));
        }

        var user = await currentUser.GetCurrentUserAsync();
        if (plans.Find(planId, user.Id, wallId, panelId) is not { } entry)
        {
            return NotFound(new ApiErrorResponse(PlanGone));
        }

        if (entry.Plan is not { } plan)
        {
            return Conflict(new ApiErrorResponse(NotReady));
        }

        try
        {
            // The accepted keys are always passed, so the service always drops what changed since the plan (stale).
            var done = await redetect.ApplyAsync(plan, new HashSet<string>(keys, StringComparer.Ordinal), ct);
            plans.Remove(planId, user.Id);
            return Ok(done);
        }
        catch (UserFacingException ex) when (ex.Message is PanelRedetectService.Busy or PanelRedetectService.PanelNotLive)
        {
            return Conflict(new ApiErrorResponse(ex.Message));
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } answer)
        {
            return answer;
        }
    }

    /// <summary>Cancels the plan if it still runs and throws it away. 204, also when it is gone already.</summary>
    [HttpDelete("{planId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Discard(Guid wallId, Guid panelId, Guid planId, CancellationToken ct)
    {
        if (await RefusalAsync(wallId, ct) is { } refused)
        {
            return refused;
        }

        plans.Remove(planId, (await currentUser.GetCurrentUserAsync()).Id);
        return NoContent();
    }

    private async Task<bool> IsPanelOfAsync(Guid wallId, Guid panelId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        return await db.WallPanels.AnyAsync(p => p.Id == panelId && p.WallId == wallId, ct);
    }

    /// <summary>404 for anyone who is not a member, 403 for a member who may not edit holds; null for an editor.</summary>
    private async Task<IActionResult?> RefusalAsync(Guid wallId, CancellationToken ct)
    {
        var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        if (caller is not { IsMember: true })
        {
            return NotFound();
        }

        return caller.CanEditHolds ? null : StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(EditorsOnly));
    }
}
