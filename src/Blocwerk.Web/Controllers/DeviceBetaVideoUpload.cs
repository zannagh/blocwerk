// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The companion app's beta clip upload, for a wall's boulder and a gym section's: the size check, the replay receipt and the
/// browser's streamed upload (<see cref="BetaVideoUploadEndpoint.UploadAsync"/>), answered in the queue's envelope.
/// </summary>
internal static class DeviceBetaVideoUpload
{
    private const string SessionExpired = "Your session has expired. Sign in to sync.";

    /// <summary>Takes one clip for <paramref name="boulderId"/>.</summary>
    /// <param name="http">The request with the multipart body.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="clientRequestId">The replay key, or null.</param>
    /// <param name="findAsync">The refusal when the caller does not reach the boulder on this route, else null.</param>
    /// <param name="forbidden">The refusal when the caller may not add a clip there; a replay is answered before it.</param>
    /// <param name="videos">The clips.</param>
    /// <param name="currentUser">Who calls.</param>
    /// <param name="receipts">The replay keys.</param>
    /// <param name="storage">The clip store.</param>
    /// <param name="quota">The uploader's quota.</param>
    /// <param name="settings">The server's size cap.</param>
    /// <param name="loggers">For the upload's log.</param>
    /// <param name="ct">Cancels the upload.</param>
    public static async Task<IActionResult> RunAsync(
        HttpContext http,
        Guid boulderId,
        Guid? clientRequestId,
        Func<Task<IActionResult?>> findAsync,
        IActionResult forbidden,
        IBetaVideoService videos,
        ICurrentUserService currentUser,
        DeviceWriteReceiptService receipts,
        IBetaVideoStorage storage,
        BetaVideoQuota quota,
        BlocwerkSettings settings,
        ILoggerFactory loggers,
        CancellationToken ct)
    {
        if (clientRequestId == Guid.Empty)
        {
            return OfflineActionRunner.Permanent(ClientRequestIds.EmptyMessage);
        }

        var cap = Math.Min(DeviceBetaVideosController.MaxUploadBytes, settings.BetaVideo.MaxUploadBytes);
        if (SizeRefusal(http.Request.ContentLength, cap) is { } tooBig)
        {
            return tooBig;
        }

        Guid userId;
        try
        {
            if (await findAsync() is { } missing)
            {
                return missing;
            }

            userId = (await currentUser.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            return DeviceWriteAnswers.Refused(StatusCodes.Status401Unauthorized, SessionExpired);
        }

        var claim = await receipts.ClaimAsync(userId, clientRequestId, DeviceBetaVideosController.ReceiptKind, boulderId, ct);
        if (claim.State == DeviceWriteClaimState.Replay)
        {
            return OfflineActionRunner.Applied(clientRequestId, new DeviceVideoId(claim.SubjectId!.Value));
        }

        if (DeviceWriteAnswers.Refusal(claim) is { } refused)
        {
            return refused;
        }

        // A hard deadline, so a receipt is never taken over while its upload may still be running.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(DeviceWriteReceiptService.RequestTimeout);
        var result = await BetaVideoUploadEndpoint.UploadAsync(boulderId, http, videos, storage, quota, cap, loggers, deadline.Token);
        if (result is Ok<BetaVideoInfo> { Value: { } info })
        {
            await receipts.CompleteAsync(userId, clientRequestId, info.Id, ct);
            return OfflineActionRunner.Applied(clientRequestId, new DeviceVideoId(info.Id));
        }

        await receipts.ReleaseAsync(userId, clientRequestId);
        return result is ForbidHttpResult ? forbidden : Refusal(result);
    }

    // A missing Content-Length (411) or one over the cap (413), refused before a byte is read.
    private static IActionResult? SizeRefusal(long? contentLength, long cap) => contentLength switch
    {
        null => DeviceWriteAnswers.Refused(StatusCodes.Status411LengthRequired, "Send the clip with a Content-Length."),
        > 0 and var length when length > cap =>
            DeviceWriteAnswers.Refused(StatusCodes.Status413PayloadTooLarge, $"Clips must not exceed {cap >> 20} MB."),
        _ => null,
    };

    // The web upload's own refusals, in the queue's envelope.
    private static IActionResult Refusal(IResult result) => result switch
    {
        JsonHttpResult<ApiErrorResponse> { StatusCode: StatusCodes.Status403Forbidden, Value: { Code: TermsNotAcceptedException.Code } } =>
            OfflineActionRunner.TermsRefusal(),
        JsonHttpResult<ApiErrorResponse> { StatusCode: StatusCodes.Status403Forbidden, Value: { } guest } =>
            OfflineActionRunner.Error(StatusCodes.Status403Forbidden, guest.Message, permanent: true),
        BadRequest<string> bad => DeviceWriteAnswers.Refused(StatusCodes.Status400BadRequest, bad.Value ?? "Bad upload."),
        UnauthorizedHttpResult => DeviceWriteAnswers.Refused(StatusCodes.Status401Unauthorized, SessionExpired),

        // The quota frees up only as old uploads age out; the queue drops the entry and shows the message.
        Conflict<string> full => OfflineActionRunner.Error(StatusCodes.Status409Conflict, full.Value ?? "Beta video quota reached.", permanent: true),
        _ => OfflineActionRunner.Error(StatusCodes.Status500InternalServerError, "The upload could not be processed.", permanent: false),
    };
}
