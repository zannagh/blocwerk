// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>
/// A wall's part of Wall Training for the companion app, as the card in the web's wall settings and the offer after an
/// update: the owner's switch, what training photos can be made now, and making them, through
/// <see cref="ITrainingWallConsentService"/> and <see cref="ITrainingWallPhotoService"/> and so under the same rules.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Everybody but the wall's owner gets a bare 404, admins of the wall included,
/// and so does the owner of a gym section or the demo wall. 403 <c>{ message }</c> while Wall Training is off for the
/// account or its notice unread, 409 <c>{ message }</c> when the text or the wall changed since the app read them, or the
/// wall is not ready.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/training")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceWallTrainingController(
    ITrainingAccessService access,
    ITrainingWallConsentService consent,
    ITrainingWallPhotoService photos,
    ILogger<DeviceWallTrainingController> logger) : ControllerBase
{
    /// <summary>The refusal of an agreement to an older text.</summary>
    public const string OtherText = "The text has changed. Read it again.";

    /// <summary>The refusal of an offer made before the wall was updated.</summary>
    public const string OtherWall = "The wall was updated meanwhile. Look at the offer again.";

    /// <summary>The refusal of one panel whose photo changed while the training photos were made.</summary>
    public const string OtherPhoto = "The photo was changed meanwhile. Try again.";

    /// <summary>The services' refusals that are a 409, and what the app says: some of theirs name the website's page.</summary>
    private static readonly IReadOnlyDictionary<string, string> Conflicts = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [TrainingWallConsentService.OtherText] = OtherText,
        [TrainingWallPhotoService.UpdatedMeanwhile] = OtherWall,
        [TrainingWallPhotoService.SwitchedOff] = TrainingWallPhotoService.SwitchedOff,
        [TrainingWallPhotoService.NotFinished] = TrainingWallPhotoService.NotFinished,
        [TrainingWallPhotoService.NoPhotos] = TrainingWallPhotoService.NoPhotos,
        [TrainingUploadSlots.Busy] = TrainingUploadSlots.Busy,
    };

    /// <summary>
    /// The switch, with the text the owner agrees to and its version. Also 404 while it is off and Wall Training is off for
    /// the account: there is nothing to switch.
    /// </summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceTrainingWall>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Get(Guid wallId, CancellationToken ct) => RunAsync(() => StateAsync(wallId, ct));

    /// <summary>
    /// The owner agrees to the text of <c>textVersion</c>: switches on, or accepts a changed text. Makes no photo. Sending it
    /// again changes nothing. 409 for another version than the current one: read the switch again and show the new text.
    /// </summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingWall>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> SwitchOn(Guid wallId, [FromBody] DeviceTrainingWallAgreement? body, CancellationToken ct) =>
        body?.TextVersion is not { } version
            ? Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { textVersion }.")))
            : RunAsync(async () =>
            {
                await consent.SwitchOnAsync(wallId, version, ct);
                return await StateAsync(wallId, ct);
            });

    /// <summary>Switches off and takes back every training photo made from the wall. Also while Wall Training is off for the owner.</summary>
    [HttpDelete]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingWallOff>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> SwitchOff(Guid wallId, CancellationToken ct) => RunAsync(async () =>
        Ok(new DeviceTrainingWallOff(await consent.SwitchOffAsync(wallId, ct))));

    /// <summary>The panel photos training photos can be made from now; <c>generation</c> null when nothing is offered.</summary>
    [HttpGet("offer")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceTrainingWallOffer>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Offer(Guid wallId, CancellationToken ct) => RunAsync(async () =>
        await consent.GetAsync(wallId, ct) is null
            ? NotFound()
            : Ok(DeviceTrainingWallOffer.From(await photos.OfferAsync(wallId, ct))));

    /// <summary>
    /// Makes a training photo from each panel photo that has none yet, for the offer's <c>generation</c>; detection starts in
    /// the background. After a lost answer send it again: nothing is made twice.
    /// </summary>
    [HttpPost("photos")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingWallMade>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Make(Guid wallId, [FromBody] DeviceTrainingWallMake? body, CancellationToken ct) =>
        body?.Generation is not { } generation
            ? Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { generation }.")))
            : RunAsync(async () =>
            {
                // The service says "switched off" for any wall that is not the caller's; here that is a 404, as everywhere.
                if (await consent.GetAsync(wallId, ct) is null)
                {
                    return NotFound();
                }

                var result = await photos.MakeAsync(wallId, generation, ct);
                return Ok(new DeviceTrainingWallMade(
                    result.Made, result.AlreadyThere, [.. result.Refused.Select(r => new DeviceTrainingWallRefusal(r.PanelId, Said(r.Message)))]));
            });

    private static string Said(string message) =>
        message == TrainingWallPhotoStore.PhotoChanged ? OtherPhoto : Conflicts.GetValueOrDefault(message, message);

    private async Task<IActionResult> StateAsync(Guid wallId, CancellationToken ct) =>
        await consent.GetAsync(wallId, ct) is { } state
            ? Ok(DeviceTrainingWall.From(state, (await access.MineAsync(ct)).NoticeUnread))
            : NotFound();

    private async Task<IActionResult> RunAsync(Func<Task<IActionResult>> call)
    {
        try
        {
            return await call();
        }
        catch (Exception ex) when (ex.Message is TrainingWallConsentService.OwnerOnly or TrainingWallConsentService.NotThisWall)
        {
            return NotFound();
        }
        catch (TrainingRefusedException ex)
        {
            return Conflicts.TryGetValue(ex.Message, out var said)
                ? Conflict(new ApiErrorResponse(said))
                : BadRequest(new ApiErrorResponse(ex.Message));
        }
        catch (Exception ex) when (ex is KioskRestrictedException or ApiKeySessionRestrictedException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse("Wall Training is not available here."));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or UserFacingException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(ex.Message));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "A Wall Training request from the app about a wall failed");
            return StatusCode(StatusCodes.Status500InternalServerError, new ApiErrorResponse(UserFacingException.GenericMessage));
        }
    }
}
