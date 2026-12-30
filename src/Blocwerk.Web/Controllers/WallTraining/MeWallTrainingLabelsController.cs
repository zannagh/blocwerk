// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>
/// Labelling a training photo from the app, as the web's label editor: the draft's holds and areas, saving an edit or
/// the areas against the stamp they were made on, "Right", "Detect again", and Confirm with its check, through
/// <see cref="ITrainingDraftService"/> and <see cref="ITrainingBundleService"/> and so under the browser's rules.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Another user's project is 404 on every route, and one that is not a draft
/// any more is 404 on a save. A save from another page meanwhile is 409 <c>{ message }</c> (read the draft again); a refusal of the labels or
/// of Confirm is 400 <c>{ message }</c>; switched off, 403.
/// </remarks>
[ApiController]
[Route("api/v1/me/wall-training/projects/{projectId:guid}")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeWallTrainingLabelsController(
    ITrainingDraftService drafts,
    ITrainingBundleService bundles,
    ILogger<MeWallTrainingLabelsController> logger) : ControllerBase
{
    /// <summary>The refusal of an added hold whose id a stored hold already has.</summary>
    public const string AddedIdTaken = "A new hold has the id of a hold already labelled. Give it a new id.";

    /// <summary>The refusal of a save made on labels saved meanwhile from another page, as the web says it.</summary>
    public const string Stale = "The labels were saved meanwhile from another page. Load the newest labels first.";

    /// <summary>The labels as the editor opens them, with the stamp to save against.</summary>
    [HttpGet("draft")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceTrainingDraft>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Draft(Guid projectId, CancellationToken ct) => RunAsync(async () =>
        await drafts.GetAsync(projectId, ct) is { } draft ? Ok(DeviceTrainingDraft.From(draft)) : NotFound());

    /// <summary>
    /// One editor save: added, changed and deleted holds. A changed hold keeps what the app does not carry (holes,
    /// stacking); a changed outline drops the spline points it was drawn from.
    /// </summary>
    [HttpPut("draft")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingSaved>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> SaveDraft(Guid projectId, [FromBody] DeviceTrainingDraftSave? body, CancellationToken ct) =>
        body?.Stamp is not { } stamp
            ? Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { stamp, added, updated, deleted }.")))
            : RunAsync(async () =>
            {
                if (await drafts.GetAsync(projectId, ct) is not { } draft)
                {
                    return NotFound();
                }

                var stored = draft.Labels.Holds.ToDictionary(h => h.Id);
                if ((body.Added ?? []).Any(h => stored.ContainsKey(h.Id)))
                {
                    // An add would overwrite the stored hold and lose what the app does not carry (holes, stacking).
                    return BadRequest(new ApiErrorResponse(AddedIdTaken));
                }

                var changes = new TrainingDraftChanges(
                    [.. (body.Added ?? []).Select(h => h.ToHold(projectId, null))],
                    [.. (body.Updated ?? []).Select(h => h.ToHold(projectId, stored.GetValueOrDefault(h.Id)))],
                    [.. body.Deleted ?? []]);
                return Saved(await drafts.SaveAsync(projectId, stamp, changes, ct));
            });

    /// <summary>Replaces the areas and the whole-image statement.</summary>
    [HttpPut("areas")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingSaved>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> SaveAreas(Guid projectId, [FromBody] DeviceTrainingAreasSave? body, CancellationToken ct) =>
        body?.Stamp is not { } stamp
            ? Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { stamp, areas, wholeImageChecked }.")))
            : RunAsync(async () => Saved(await drafts.SaveAreasAsync(
                projectId, stamp, [.. (body.Areas ?? []).Select(a => a.ToArea())], body.WholeImageChecked, ct)));

    /// <summary>
    /// "Right": the hold needs no change and counts as checked; <c>right: false</c> takes that back. What the draft says
    /// already is answered without a save, so taking back what nobody said changes nothing.
    /// </summary>
    [HttpPut("holds/{holdId:guid}/right")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingRightSaved>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> SayRight(Guid projectId, Guid holdId, [FromBody] DeviceTrainingRight? body, CancellationToken ct) =>
        body is not { Stamp: { } stamp, Right: { } right }
            ? Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { stamp, right }.")))
            : RunAsync(async () =>
            {
                if (await drafts.GetAsync(projectId, ct) is not { } draft)
                {
                    return NotFound();
                }

                if (draft.Editable && draft.Stamp == stamp
                    && draft.Labels.Holds.FirstOrDefault(h => h.Id == holdId) is { } hold && (hold.Vouched == true) == right)
                {
                    return Ok(new DeviceTrainingRightSaved(stamp, draft.Unchecked ?? []));
                }

                var result = await drafts.SayRightAsync(projectId, stamp, holdId, right, ct);
                if (result.Outcome != TrainingSaveOutcome.Saved)
                {
                    return Saved(result);
                }

                var after = await drafts.GetAsync(projectId, ct);
                return Ok(new DeviceTrainingRightSaved(result.Stamp, after?.Stamp == result.Stamp ? after.Unchecked ?? [] : null));
            });

    /// <summary>"Detect again" after detection failed (at most three tries in all, as on the web).</summary>
    [HttpPost("detect-again")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> DetectAgain(Guid projectId, CancellationToken ct) => RunAsync(async () =>
    {
        if (await drafts.GetAsync(projectId, ct) is null)
        {
            return NotFound();
        }

        return await drafts.RetryDetectionAsync(projectId, ct)
            ? NoContent()
            : Conflict(new ApiErrorResponse("Detection cannot be started again for this photo."));
    });

    /// <summary>
    /// What Confirm would say now: its blocks, its warnings and the counts. With <c>wholeImageChecked</c>, what it would say
    /// if that were saved as given; nothing is saved.
    /// </summary>
    [HttpGet("confirm-check")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceTrainingCheck>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Check(Guid projectId, [FromQuery] bool? wholeImageChecked, CancellationToken ct) => RunAsync(async () =>
        await (wholeImageChecked is { } whole ? bundles.CheckAsync(projectId, whole, ct) : bundles.CheckAsync(projectId, ct)) is { } check
            ? Ok(DeviceTrainingCheck.From(check))
            : NotFound());

    /// <summary>Freezes the draft saved at the stamp into the next version; answers its number.</summary>
    [HttpPost("confirm")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingConfirmed>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Confirm(Guid projectId, [FromBody] DeviceTrainingConfirm? body, CancellationToken ct) =>
        body?.Stamp is not { } stamp
            ? Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { stamp }.")))
            : RunAsync(async () => await drafts.GetAsync(projectId, ct) is null
                ? NotFound()
                : Ok(new DeviceTrainingConfirmed(await bundles.ConfirmAsync(projectId, stamp, ct))));

    private IActionResult Saved(TrainingSaveResult result) => result.Outcome switch
    {
        TrainingSaveOutcome.Saved => Ok(new DeviceTrainingSaved(result.Stamp)),
        TrainingSaveOutcome.Stale => Conflict(new ApiErrorResponse(Stale)),
        _ => NotFound(),
    };

    /// <summary>Refusals of the labels or of Confirm 400, switched off 403, anything else a logged 500.</summary>
    private async Task<IActionResult> RunAsync(Func<Task<IActionResult>> call)
    {
        try
        {
            return await call();
        }
        catch (TrainingRefusedException ex)
        {
            return BadRequest(new ApiErrorResponse(ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(ex.Message));
        }
        catch (UserFacingException ex)
        {
            return BadRequest(new ApiErrorResponse(ex.Message));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "A Wall Training labelling request from the app failed");
            return StatusCode(StatusCodes.Status500InternalServerError, new ApiErrorResponse(UserFacingException.GenericMessage));
        }
    }
}
