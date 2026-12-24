// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Contracts.Documents;
using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.State.Live;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The web's page of a boulder in a gym's section, for the companion app: the boulder with the caller's logs and the stars,
/// and its comments. Videos are <see cref="DeviceGymBetaVideosController"/>, grade votes <see cref="DeviceGymGradeVotesController"/>.
/// Logs, stars, comments and reports are written on the routes a wall's boulder uses.
/// </summary>
/// <remarks>A linked device key only, never cached, counted in the key's sync limit. The services decide who reads and what names are shown.</remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeySyncRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymBouldersController(ISectionBoulderService boulders, ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>The most comments one call answers.</summary>
    public const int MaxComments = 500;

    /// <summary>The boulder, what the caller may do there, the stars and the caller's own logs.</summary>
    [HttpGet]
    [ProducesResponseType<DeviceSectionBoulderPage>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(
        Guid gymId,
        Guid boulderId,
        [FromServices] IGymService gyms,
        [FromServices] IAttemptService attempts,
        [FromServices] IBoulderFeedbackService feedback,
        CancellationToken ct = default) =>
        DeviceGymBoulderCall.RunAsync(
            boulders,
            gymId,
            boulderId,
            async found =>
            {
                var gym = await gyms.GetAsync(gymId, ct);
                var logs = (await attempts.GetAttemptsForBoulderAsync(boulderId)).Select(DeviceSectionLog.From).ToList();
                return Ok(DeviceSectionBoulderPage.From(found, gym!.Name, await feedback.GetRatingAsync(boulderId), logs));
            },
            ct);

    /// <summary>The newest comments, 10 unless <paramref name="limit"/> asks for more, as the web's "Load more" does.</summary>
    [HttpGet("comments")]
    [ProducesResponseType<DeviceSectionComments>(StatusCodes.Status200OK)]
    public Task<IActionResult> Comments(
        Guid gymId,
        Guid boulderId,
        [FromServices] ICommentService comments,
        [FromQuery] int limit = CommentList.PageSize,
        CancellationToken ct = default) =>
        DeviceGymBoulderCall.RunAsync(
            boulders,
            gymId,
            boulderId,
            async _ =>
            {
                var me = (await currentUser.GetCurrentUserAsync()).Id;
                var (items, total) = await comments.GetCommentsAsync(boulderId, 0, Math.Clamp(limit, 1, MaxComments));
                return Ok(new DeviceSectionComments(items.Select(c => Row(c, me)).ToList(), total));
            },
            ct);

    // The service took the account off everybody else's comment; what is left of them is the name.
    private static CommentsDocumentComment Row(BoulderComment comment, Guid me) => new(
        comment.Id,
        comment.BoulderId,
        comment.UserId == Guid.Empty
            ? new FeedActor(null, comment.User.Name, false, null)
            : LeafAuthors.Describe(comment.User, FeedViewer.Member(me)),
        comment.Text,
        comment.CreatedAt);
}
