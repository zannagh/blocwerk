// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The 3D model a scan of a wall without one proposed (<c>docs/scan-processing.md</c>, "A wall's first model from a scan"),
/// for the companion app's confirmation screen: read it, confirm it with the main surface's angle and the unsure pieces to
/// keep, or discard it. Through <see cref="IWallScanProcessService"/>. Whoever may process the wall's scans reads it (its
/// owner and admins, administrators of the installation); only the wall's own admins confirm or discard it, an administrator
/// of the installation gets 403 with a sentence. A member without the role gets 403, anyone else 404.
/// </summary>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/scans/{scanId:guid}/proposed-model")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceScanProposalController(
    IDbContextFactory<BlocwerkDbContext> contexts, ICurrentUserService currentUser, IWallScanProcessService processing) : ControllerBase
{
    /// <summary>The proposal: outline and surfaces in a front view, unsure pieces, outline edges and warnings. 409 when none waits.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<ScanModelProposal>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid wallId, Guid scanId, CancellationToken ct) =>
        RunAsync(wallId, async () => Ok(await processing.GetProposalAsync(wallId, scanId, ct)), ct);

    /// <summary>
    /// Confirms the proposal (body optional): it becomes the wall's model and the scan's update is prepared from it, as after
    /// any scan. 202 while that runs in the background, 200 once it is done.
    /// </summary>
    [HttpPost("confirm")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<ScanImportOutcome>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScanImportOutcome>(StatusCodes.Status202Accepted)]
    public Task<IActionResult> Confirm(Guid wallId, Guid scanId, [FromBody] ScanModelConfirmation? confirmation, CancellationToken ct) =>
        RunAsync(
            wallId,
            async () =>
            {
                var outcome = await processing.ConfirmProposalAsync(wallId, scanId, confirmation ?? new ScanModelConfirmation(null, null), ct);
                return outcome.Status == WallCaptureStatus.Importing ? Accepted(outcome) : Ok(outcome);
            },
            ct);

    /// <summary>Discards the proposal ("scan again"): the wall keeps no model, the scan fails with its result kept. The body is optional.</summary>
    [HttpPost("discard")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Discard(Guid wallId, Guid scanId, [FromBody] ScanModelDiscard? discard, CancellationToken ct) =>
        RunAsync(
            wallId,
            async () =>
            {
                await processing.DiscardProposalAsync(wallId, scanId, discard?.ModelId, ct);
                return NoContent();
            },
            ct);

    private async Task<IActionResult> RunAsync(Guid wallId, Func<Task<IActionResult>> action, CancellationToken ct)
    {
        if (!await processing.MayProcessAsync(wallId, ct))
        {
            return await CallerAsync(wallId, ct) is { IsMember: true }
                ? DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, DeviceWallRefusal.AdminsOnly)
                : NotFound();
        }

        try
        {
            return await action();
        }
        catch (ScanUploadException ex)
        {
            return DeviceWallRefusal.Refused(ex.StatusCode, ex.Message);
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
