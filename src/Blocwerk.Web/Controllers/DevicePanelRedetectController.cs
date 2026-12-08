// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Redetect;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The hold editor's "Re-detect" for the companion app, through the editor's own calls on
/// <see cref="IPanelRedetectService"/>: run the detector on a panel photo and get its proposals, then apply the accepted
/// ones (the service works the decisions out again against the holds as they are then, and names the stale ones), or
/// throw the plan away. The plan waits on the server between the two (<see cref="RedetectPlanStore"/>), as the web keeps it
/// in the page.
/// </summary>
/// <remarks>
/// A linked device key only, never cached, per-key write limit. The hold editors (owner, admins, moderators), as on the
/// web: anyone who is not a member (and an unknown wall) gets a bare 404, a member without the role 403 <c>{ message }</c>;
/// the service refuses the rest (re-detect turned off for the installation, merges for a non-admin) with its message.
/// Planning runs while the request waits, a minute or two as on the web; a dropped request cancels it.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/panels/{panelId:guid}/redetect")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeyWriteRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DevicePanelRedetectController(
    IPanelRedetectService redetect,
    RedetectPlanStore plans,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>The refusal for a member who may not edit holds.</summary>
    public const string EditorsOnly = "Only the wall's admins and moderators can edit holds.";

    /// <summary>The answer for a plan that is not (or no longer) kept.</summary>
    public const string PlanGone = "That re-detect plan is gone (applied, discarded, expired or the server restarted). Re-detect again.";

    /// <summary>
    /// Runs the detector on the panel's live photo and answers the proposals with the detections they come from. A plan
    /// with proposals is kept for <see cref="RedetectPlanStore.Lifetime"/> under <c>planId</c>; one without has none.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<DeviceRedetectPlanResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<DeviceRedetectPlanResponse>> Plan(Guid wallId, Guid panelId, CancellationToken ct) =>
        ForEditorAsync<DeviceRedetectPlanResponse>(wallId, ct, async userId =>
        {
            var plan = await redetect.PlanAsync(wallId, panelId, ct);
            if (plan.Proposals.Count == 0)
            {
                return DeviceRedetectPlanResponse.From(plan, null, null);
            }

            var (planId, expiresAt) = plans.Add(userId, plan);
            return DeviceRedetectPlanResponse.From(plan, planId, expiresAt);
        });

    /// <summary>
    /// Applies the accepted proposals (their keys; left out, what the service applies unasked) and forgets the plan.
    /// Answers what was done; a proposal whose holds changed since is skipped and named in <c>stale</c>.
    /// </summary>
    [HttpPost("{planId:guid}/apply")]
    [ProducesResponseType<PanelRedetectSummary>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<PanelRedetectSummary>> Apply(
        Guid wallId, Guid panelId, Guid planId, [FromBody] DeviceRedetectApplyRequest? body, CancellationToken ct) =>
        ForEditorAsync<PanelRedetectSummary>(wallId, ct, async userId =>
        {
            var plan = plans.Find(planId, userId, wallId, panelId) ?? throw new KeyNotFoundException(PlanGone);
            var accepted = body?.Accepted is { } keys ? new HashSet<string>(keys, StringComparer.Ordinal) : null;
            var done = await redetect.ApplyAsync(plan, accepted, ct);
            plans.Remove(planId, userId);
            return done;
        });

    /// <summary>Throws the plan away. 204, also when it is gone already.</summary>
    [HttpDelete("{planId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Discard(Guid wallId, Guid panelId, Guid planId, CancellationToken ct)
    {
        var result = await ForEditorAsync<bool>(wallId, ct, userId =>
        {
            plans.Remove(planId, userId);
            return Task.FromResult(true);
        });
        return result.Result is OkObjectResult ? NoContent() : result.Result!;
    }

    private async Task<ActionResult<T>> ForEditorAsync<T>(Guid wallId, CancellationToken ct, Func<Guid, Task<T>> call)
    {
        var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        if (caller is not { IsMember: true })
        {
            return NotFound();
        }

        if (!caller.CanEditHolds)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(EditorsOnly));
        }

        try
        {
            return Ok(await call(caller.UserId));
        }
        catch (KeyNotFoundException)
        {
            return NotFound(new ApiErrorResponse(PlanGone));
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } answer)
        {
            return (ActionResult)answer;
        }
    }
}
