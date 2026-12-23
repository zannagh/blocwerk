// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The beta clips of a boulder in a gym's section for the companion app: the web page's list, upload and delete. Playback is
/// <see cref="DeviceBetaVideoPlaybackController"/>, as for a wall's clips. The shapes are those of
/// <see cref="DeviceBetaVideosController"/>.
/// </summary>
/// <remarks>A linked device key only, never cached. The services decide whose clips are listed, who adds one and who deletes one.</remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/beta-videos")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymBetaVideosController(
    ISectionBoulderService boulders,
    IBetaVideoService videos,
    ICurrentUserService currentUser,
    DeviceWriteReceiptService receipts) : ControllerBase
{
    private const string ClipNotFound = "Beta video not found";

    /// <summary>The clips the caller is shown, newest first.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceBetaVideoResponse>>(StatusCodes.Status200OK)]
    public Task<IActionResult> List(Guid gymId, Guid boulderId, CancellationToken ct = default) =>
        DeviceGymBoulderCall.RunAsync(
            boulders,
            gymId,
            boulderId,
            async _ =>
            {
                var me = (await currentUser.GetCurrentUserAsync()).Id;
                var list = await videos.GetVideosAsync(boulderId);
                return Ok(list.Select(v => DeviceBetaVideosController.ToResponse(v, me) with { Note = BetaClipNote.Of(v) }).ToList());
            },
            ct);

    /// <summary>Uploads one clip as multipart/form-data, as a wall's boulder takes it.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [DisableFormValueModelBinding]
    public Task<IActionResult> Upload(
        Guid gymId,
        Guid boulderId,
        [FromQuery] Guid? clientRequestId,
        [FromServices] IBetaVideoStorage storage,
        [FromServices] BetaVideoQuota quota,
        [FromServices] BlocwerkSettings settings,
        [FromServices] ILoggerFactory loggers,
        CancellationToken ct) =>
        DeviceBetaVideoUpload.RunAsync(
            HttpContext, boulderId, clientRequestId, () => FindAsync(gymId, boulderId, ct),
            videos, currentUser, receipts, storage, quota, settings, loggers, ct);

    /// <summary>Deletes a clip: the caller's own, or any for who moderates there.</summary>
    [HttpDelete("{videoId:guid}")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Delete(
        Guid gymId, Guid boulderId, Guid videoId, [FromQuery] Guid? clientRequestId, CancellationToken ct = default) =>
        DeviceGymBoulderCall.RunAsync(
            boulders,
            gymId,
            boulderId,
            async _ =>
            {
                // Only a clip the caller is shown: the route tells of no other.
                if (!(await videos.GetVideosAsync(boulderId)).Any(v => v.Id == videoId))
                {
                    return DeviceWriteAnswers.Refused(StatusCodes.Status404NotFound, ClipNotFound);
                }

                try
                {
                    await videos.DeleteVideoAsync(videoId);
                    return OfflineActionRunner.Applied(clientRequestId, new { videoId });
                }
                catch (InvalidOperationException ex) when (ex.Message == ClipNotFound)
                {
                    return DeviceWriteAnswers.Refused(StatusCodes.Status404NotFound, ClipNotFound);
                }
            },
            ct);

    // Who reads the boulder but may not add to it reads why, where the service would only say "not found".
    private async Task<IActionResult?> FindAsync(Guid gymId, Guid boulderId, CancellationToken ct)
    {
        if (await boulders.GetAsync(boulderId, ct) is not { } found || found.GymId != gymId)
        {
            return DeviceWriteAnswers.Refused(StatusCodes.Status404NotFound, DeviceGymBoulderCall.NotFoundMessage);
        }

        try
        {
            await videos.EnsureCanUploadAsync(boulderId);
            return null;
        }
        catch (TermsNotAcceptedException)
        {
            return OfflineActionRunner.TermsRefusal();
        }
        catch (UserFacingException ex)
        {
            // The day's limit.
            return OfflineActionRunner.Error(StatusCodes.Status409Conflict, ex.Message, permanent: true);
        }
        catch (InvalidOperationException)
        {
            return DeviceWriteAnswers.Refused(StatusCodes.Status403Forbidden, GymClimberAccess.NotNow);
        }
    }
}
