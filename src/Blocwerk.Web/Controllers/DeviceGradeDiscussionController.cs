// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The discussion about a disputed grade of a wall's boulder, for the companion app (<see cref="IGradeDisputeThreadService"/>).
/// Apart from the boulder's comments: it lives while the grade is disputed and is closed when the setters decide. Every
/// route answers <c>{ discussion }</c>. Comments of a gym's section: <see cref="DeviceGymGradeDiscussionController"/>.
/// </summary>
/// <remarks>A linked device key and a member of the wall; anybody else gets 404. Posting with a <c>clientRequestId</c> is safe to retry.</remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-discussion")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGradeDiscussionController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IBoulderService boulders,
    IGradeDisputeThreadService threads) : ControllerBase
{
    /// <summary>The discussion of one grade. <paramref name="includeClosed"/> also reads the messages of a closed round.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGradeDiscussion>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid wallId, Guid boulderId, [FromQuery] int lap = 1, [FromQuery] bool includeClosed = false, CancellationToken ct = default) =>
        RunAsync(wallId, boulderId, lap, includeClosed, null, ct);

    /// <summary>Writes a message in the open discussion.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeDiscussion>(StatusCodes.Status200OK)]
    public Task<IActionResult> Post(Guid wallId, Guid boulderId, [FromBody] DeviceGradeDiscussionRequest request, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(request.Text)
            ? Task.FromResult(DeviceGradeDiscussionCall.TextMissing())
            : RunAsync(wallId, boulderId, request.Lap, false, () => threads.PostAsync(boulderId, request.Lap, request.Text, request.ClientRequestId, ct), ct);

    /// <summary>Removes a message: one's own, or any as an admin of the wall.</summary>
    [HttpDelete("messages/{messageId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeDiscussion>(StatusCodes.Status200OK)]
    public Task<IActionResult> Delete(Guid wallId, Guid boulderId, Guid messageId, [FromQuery] int lap = 1, CancellationToken ct = default) =>
        RunAsync(wallId, boulderId, lap, false, () => threads.DeleteAsync(messageId, ct), ct);

    private Task<IActionResult> RunAsync(Guid wallId, Guid boulderId, int lap, bool includeClosed, Func<Task>? write, CancellationToken ct) =>
        DeviceBoulderCall.RunAsync(
            contexts,
            currentUser,
            boulders,
            wallId,
            boulderId,
            _ => DeviceGradeDiscussionCall.AnswerAsync(this, threads, boulderId, lap, includeClosed, write, ct),
            ct);
}
