// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>
/// Merge, split and their undo on a training draft for the companion app, through the label editor's own
/// <see cref="TrainingMergeSplitService"/>. The bodies and answers are the wall's hold tools' (<c>…/walls/{id}/holds</c>)
/// with the draft's stamp added.
/// </summary>
/// <remarks>
/// A linked device key only, the project's owner only: another user's project and one that is not a draft any more are
/// 404. A merge or split made on labels saved meanwhile is 409, a refused one 400 <c>{ message }</c>; switched off, 403.
/// </remarks>
[ApiController]
[Route("api/v1/me/wall-training/projects/{projectId:guid}/holds")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeyWriteRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeWallTrainingHoldToolsController(
    ITrainingDraftService drafts,
    TrainingDraftWriter writer,
    ITrainingAccessService access,
    TrainingMergeSplitUndo undo,
    ILogger<MeWallTrainingHoldToolsController> logger) : ControllerBase
{
    private const string PairShape = "Send firstId and secondId: the two holds.";
    private const string StampShape = "Send stamp: the draft's stamp as read.";

    /// <summary>What merging the two holds would look like, and which one should stay. Changes nothing.</summary>
    [HttpPost("merge/preview")]
    [ProducesResponseType<HoldMergePreview>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> PreviewMerge(Guid projectId, [FromBody] DeviceTrainingPairRequest? body, CancellationToken ct) =>
        body is { FirstId: { } first, SecondId: { } second }
            ? RunAsync(projectId, null, async tools => Ok(await tools.PreviewMergeAsync(projectId, first, second, ct)), ct)
            : Refused(PairShape);

    /// <summary>Merges <c>secondId</c> into <c>firstId</c> and saves the draft.</summary>
    [HttpPost("merge")]
    [ProducesResponseType<DeviceTrainingToolResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Merge(Guid projectId, [FromBody] DeviceTrainingPairRequest? body, CancellationToken ct)
    {
        if (body is not { FirstId: { } kept, SecondId: { } removed })
        {
            return Refused(PairShape);
        }

        return body.Stamp is not { } stamp
            ? Refused(StampShape)
            : RunAsync(projectId, stamp, async tools => Saved(tools, await tools.MergeAsync(projectId, kept, removed, ct)), ct);
    }

    /// <summary>What cutting the hold along the stroke would do; a cut that does not work says why in <c>refusal</c>.</summary>
    [HttpPost("{holdId:guid}/split/preview")]
    [ProducesResponseType<HoldSplitPreview>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> PreviewSplit(
        Guid projectId, Guid holdId, [FromBody] DeviceTrainingSplitRequest? body, CancellationToken ct) =>
        body?.Stroke is { Count: >= 2 and <= DeviceHoldSplitRequest.MaxStrokePoints } stroke
            ? RunAsync(projectId, null, async tools => Ok(await tools.PreviewSplitAsync(projectId, holdId, stroke, ct)), ct)
            : Refused(DeviceHoldSplitRequest.StrokeShape);

    /// <summary>Cuts the hold in two along the stroke and saves the draft.</summary>
    [HttpPost("{holdId:guid}/split")]
    [ProducesResponseType<DeviceTrainingToolResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Split(
        Guid projectId, Guid holdId, [FromBody] DeviceTrainingSplitRequest? body, CancellationToken ct)
    {
        if (body?.Stroke is not { Count: >= 2 and <= DeviceHoldSplitRequest.MaxStrokePoints } stroke)
        {
            return Refused(DeviceHoldSplitRequest.StrokeShape);
        }

        return body.Stamp is not { } stamp
            ? Refused(StampShape)
            : RunAsync(projectId, stamp, async tools => Saved(tools, await tools.SplitAsync(projectId, holdId, stroke, [], null, ct)), ct);
    }

    /// <summary>Undoes a merge or split by the <c>batchId</c> it answered, while nothing was saved since.</summary>
    [HttpPost("tools/{batchId:guid}/undo")]
    [ProducesResponseType<DeviceTrainingUndone>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Undo(Guid projectId, Guid batchId, CancellationToken ct) => RunAsync(
        projectId,
        null,
        async tools =>
        {
            var result = await tools.UndoAsync(projectId, batchId, ct);
            return Ok(new DeviceTrainingUndone(result.Reverted, result.Error, result.Reverted ? tools.PageStamp : null));
        },
        ct);

    private static Task<IActionResult> Refused(string message) =>
        Task.FromResult<IActionResult>(new BadRequestObjectResult(new ApiErrorResponse(message)));

    private OkObjectResult Saved(TrainingMergeSplitService tools, HoldToolResult result) => Ok(new DeviceTrainingToolResult(
        result.BatchId, result.KeptHoldId, result.OtherHoldId, result.MovedBoulders, result.FlaggedForReview, tools.PageStamp!.Value));

    /// <summary>Runs on the caller's editable draft; stale labels 409, refusals 400, switched off 403.</summary>
    private async Task<IActionResult> RunAsync(
        Guid projectId, int? stamp, Func<TrainingMergeSplitService, Task<IActionResult>> call, CancellationToken ct)
    {
        try
        {
            if (await drafts.GetAsync(projectId, ct) is not { } draft)
            {
                return NotFound();
            }

            // As on a save of the labels: switched off, or the notice not read, is told so, not that the photo is gone.
            var entry = await access.MineAsync(ct);
            if (!entry.CanWork)
            {
                var message = entry.Enabled ? TrainingGate.NoticeUnreadMessage : TrainingGate.NotEnabledMessage;
                return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(message));
            }

            if (!draft.Editable)
            {
                return NotFound();
            }

            return await call(new TrainingMergeSplitService(writer, undo) { PageStamp = stamp });
        }
        catch (UserFacingException ex) when (ex.Message == TrainingMergeSplitService.StaleMessage)
        {
            return Conflict(new ApiErrorResponse(ex.Message));
        }
        catch (Exception ex) when (ex is TrainingRefusedException or UserFacingException)
        {
            return BadRequest(new ApiErrorResponse(ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(ex.Message));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "A Wall Training merge or split from the app failed");
            return StatusCode(StatusCodes.Status500InternalServerError, new ApiErrorResponse(UserFacingException.GenericMessage));
        }
    }
}
