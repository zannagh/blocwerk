// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The discussion about a disputed grade of a boulder in a gym's section for the companion app, with the bodies and answers
/// of a wall's (<see cref="DeviceGradeDiscussionController"/>). Authors a reader may not know are shown under a made-up name.
/// </summary>
/// <remarks>A linked device key only. <see cref="IGradeDisputeThreadService"/> decides who reads and who writes.</remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/grade-discussion")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymGradeDiscussionController(ISectionBoulderService boulders, IGradeDisputeThreadService threads) : ControllerBase
{
    /// <summary>The discussion of one grade. <paramref name="includeClosed"/> also reads the messages of a closed round.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGradeDiscussion>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid gymId, Guid boulderId, [FromQuery] int lap = 1, [FromQuery] bool includeClosed = false, CancellationToken ct = default) =>
        RunAsync(gymId, boulderId, lap, includeClosed, null, ct);

    /// <summary>Writes a message in the open discussion.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeDiscussion>(StatusCodes.Status200OK)]
    public Task<IActionResult> Post(Guid gymId, Guid boulderId, [FromBody] DeviceGradeDiscussionRequest request, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(request.Text)
            ? Task.FromResult(DeviceGradeDiscussionCall.TextMissing())
            : RunAsync(gymId, boulderId, request.Lap, false, () => threads.PostAsync(boulderId, request.Lap, request.Text, request.ClientRequestId, ct), ct);

    /// <summary>
    /// Removes a message: one's own, also where the caller no longer reads the boulder (then answered with no discussion),
    /// or any as one who runs the gym.
    /// </summary>
    [HttpDelete("messages/{messageId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeDiscussion>(StatusCodes.Status200OK)]
    public Task<IActionResult> Delete(Guid gymId, Guid boulderId, Guid messageId, [FromQuery] int lap = 1, CancellationToken ct = default) =>
        DeviceGymBoulderCall.TakeBackAsync(
            boulders,
            gymId,
            boulderId,
            () => RunAsync(gymId, boulderId, lap, false, () => threads.DeleteAsync(messageId, ct), ct),
            async () =>
            {
                try
                {
                    await threads.DeleteAsync(messageId, ct);
                    return Ok(new DeviceGradeDiscussion(null));
                }
                catch (InvalidOperationException ex) when (ex.Message == "Message not found")
                {
                    return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, DeviceGymBoulderCall.NotFoundMessage);
                }
            },
            ct);

    private Task<IActionResult> RunAsync(Guid gymId, Guid boulderId, int lap, bool includeClosed, Func<Task>? write, CancellationToken ct) =>
        DeviceGymBoulderCall.RunAsync(
            boulders,
            gymId,
            boulderId,
            _ => DeviceGradeDiscussionCall.AnswerAsync(this, threads, boulderId, lap, includeClosed, write, ct),
            ct);
}
