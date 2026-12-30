// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Scan.Progress;
using Blocwerk.Core.Data;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// <c>/api/v1/walls/{wallId}/standing</c> for the companion app: the wall page's two lines about the first photo's hold
/// search and the newest 3D scan, with the page's own sentences and access, and the retry of the hold search. A scan is
/// started with <c>POST /api/walls/{wallId}/scans/{scanId}/process</c>.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. A stranger gets a bare 404 as for an unknown wall. Every member reads; a guest
/// gets two nulls and a kiosk no buttons, as on the page.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/standing")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceWallStandingController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IWallService walls,
    IScanProgressService scans,
    HoldSearchJobs searches,
    IKioskContext? kiosk = null,
    RecognitionPreviews? previews = null) : ControllerBase
{
    /// <summary>The message of the 409 for a retry with nothing to retry.</summary>
    public const string NothingPending = "No hold search is waiting on this wall.";

    /// <summary>What the wall page says about the photo and the scan.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceWallStanding>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid wallId, CancellationToken ct)
    {
        try
        {
            var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
            if (caller is not { IsMember: true })
            {
                return NotFound();
            }

            var (visible, admin) = InitialPhotoStatus.Access(
                caller.IsMember, caller.IsGuest, caller.IsAdmin, kiosk?.IsKiosk == true, shareToken: null);
            return Ok(visible
                ? new DeviceWallStanding(await PhotoAsync(wallId, caller.UserId, admin, ct), await ScanAsync(wallId, admin, ct))
                : new DeviceWallStanding(null, null));
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is not null)
        {
            return DeviceWallRefusal.FromService(ex)!;
        }
    }

    /// <summary>
    /// What the hold search of the first photo has found so far, to draw while it runs. 204 when none is running, and for a guest:
    /// show the standing's sentence then. Ask about once a second, with the attempt and version of the last answer.
    /// </summary>
    [HttpGet("recognition")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceRecognitionPreview>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Recognition(
        Guid wallId, [FromQuery] Guid? attempt = null, [FromQuery] int since = 0, CancellationToken ct = default)
    {
        try
        {
            var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
            if (caller is not { IsMember: true })
            {
                return NotFound();
            }

            var (visible, _) = InitialPhotoStatus.Access(
                caller.IsMember, caller.IsGuest, caller.IsAdmin, kiosk?.IsKiosk == true, shareToken: null);
            var editor = caller.CanEditHolds && kiosk?.IsKiosk != true;
            return visible ? DeviceRecognitionPreview.Answer(previews, wallId, attempt, since, editor) : NoContent();
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is not null)
        {
            return DeviceWallRefusal.FromService(ex)!;
        }
    }

    /// <summary>Starts the failed or lost hold search of the first photo again. Admins only, not from a kiosk.</summary>
    [HttpPost("retry-photo")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RetryPhoto(Guid wallId, CancellationToken ct)
    {
        try
        {
            var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
            if (DeviceWallRefusal.UnlessAdmin(caller) is { } refused)
            {
                return refused;
            }

            if (kiosk?.IsKiosk == true)
            {
                return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, DeviceWallRefusal.AdminsOnly);
            }

            if (await PendingAsync(wallId, caller!.UserId, locallyFailed: false, ct) is null)
            {
                return DeviceWallRefusal.Refused(StatusCodes.Status409Conflict, NothingPending);
            }

            await walls.RetryInitialDetectionAsync(wallId);
            return NoContent();
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is not null)
        {
            return DeviceWallRefusal.FromService(ex)!;
        }
    }

    private async Task<bool?> PendingAsync(Guid wallId, Guid userId, bool locallyFailed, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = userId;
        return await InitialPhotoQuery.PendingAsync(db, wallId, locallyFailed, ct);
    }

    private async Task<DevicePhotoStanding?> PhotoAsync(Guid wallId, Guid userId, bool admin, CancellationToken ct)
    {
        var job = searches.Get(wallId) is { InitialPhoto: true } search ? search : null;
        var locallyFailed = job?.State == JobStates.Failed;
        if (await PendingAsync(wallId, userId, locallyFailed, ct) is not { } running)
        {
            return null;
        }

        // As the page: the button also shows while nothing searches here, after a restart of the server.
        var failed = locallyFailed && !running;
        return new DevicePhotoStanding(
            failed ? InitialPhotoStatus.Unfinished : InitialPhotoStatus.Finding, !failed, failed, admin && (failed || job is null));
    }

    private async Task<DeviceScanStanding?> ScanAsync(Guid wallId, bool admin, CancellationToken ct)
    {
        if (await scans.GetAsync(wallId, ct) is not { } scan)
        {
            return null;
        }

        var canStart = admin && scan.CanStart;
        return new DeviceScanStanding(
            scan.ScanId,
            scan.Step.ToString(),
            ScanStatusWords.Text(scan, admin),
            ScanStatusWords.IsBusy(scan.Step),
            ScanStatusWords.IsAlarm(scan.Step),
            canStart,
            canStart ? ScanStatusWords.Button(scan.Step) : null,
            admin && scan.ScanAgain,
            admin && scan.Step == ScanProgressStep.ModelWaits,
            admin && scan.Step == ScanProgressStep.UpdateFailed,
            admin && scan.Step == ScanProgressStep.ReviewWaits);
    }
}
