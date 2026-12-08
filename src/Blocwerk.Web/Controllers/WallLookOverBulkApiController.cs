// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The look-over page's group actions over the machine API, through the page's own calls on
/// <see cref="IWallLookOverService"/>: settle a kind as "fine as it is", "still there" for the holds that look unchanged,
/// remove the unused holds the update could not find, and add the detector's sure detections. Each acts only on the
/// findings the caller lists (the ones it showed) that still qualify, and answers how many it settled with the
/// look-over's state. Plus the panel photo's pixel size, which the page uses to judge a tap for "it is here".
/// </summary>
/// <remarks>
/// The same key and rule as <see cref="WallLookOverAnswersApiController"/>: a personal key with write access (a linked
/// device key is one); the service decides who may look over the wall (owner, wall admin, moderator, installation
/// admin). Writes are audited in the change journal.
/// </remarks>
[ApiController]
[Route("api/walls/{wallId:guid}/look-over")]
[Authorize(Policy = BlocwerkPolicies.HumanOrUserApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[Produces("application/json")]
[IgnoreAntiforgeryToken]
public sealed class WallLookOverBulkApiController(
    IWallLookOverService lookOver,
    ApiWriteAudit audit,
    ILogger<WallLookOverBulkApiController> logger) : WallAdminApiController(logger)
{
    /// <summary>The kinds "settle all" takes, as the page offers it.</summary>
    public static readonly IReadOnlySet<LookOverFindingKind> SettleKinds =
        new HashSet<LookOverFindingKind> { LookOverFindingKind.UnsureMatch, LookOverFindingKind.SameSpot, LookOverFindingKind.DiscardedDetection };

    /// <summary>
    /// Settles the listed open findings of <c>kind</c> as fine as they are (unsure match: same hold; same spot: both are
    /// there; discarded detection: not a hold). <c>onlyWithoutBoulders</c> keeps those a boulder uses open.
    /// </summary>
    [HttpPost("settle")]
    [ProducesResponseType<LookOverBulkAnswered>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Settle(Guid wallId, [FromBody] LookOverBulkRequest? body) =>
        body?.Kind is { } kind && SettleKinds.Contains(kind)
            ? BulkAsync(wallId, "lookover.settle", body, ids => lookOver.SettleAllAsync(wallId, kind, ids, body.OnlyWithoutBoulders))
            : Refused("Send kind: UnsureMatch, SameSpot or DiscardedDetection, and the findingIds you showed.");

    /// <summary>"Still there" for the listed holds the update could not find that look unchanged and no boulder uses.</summary>
    [HttpPost("keep-unchanged")]
    [ProducesResponseType<LookOverBulkAnswered>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> KeepUnchanged(Guid wallId, [FromBody] LookOverBulkRequest? body) =>
        BulkAsync(wallId, "lookover.keep-unchanged", body, ids => lookOver.KeepUnchangedAsync(wallId, ids));

    /// <summary>
    /// Removes, as one revertable step, the listed holds the update could not find that no boulder uses
    /// (<c>onlyCovered</c>: only those under a new hold).
    /// </summary>
    [HttpPost("remove-unused")]
    [ProducesResponseType<LookOverBulkAnswered>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> RemoveUnused(Guid wallId, [FromBody] LookOverBulkRequest? body) =>
        BulkAsync(wallId, "lookover.remove-unused", body, ids => lookOver.RemoveUnusedAsync(wallId, ids, body!.OnlyCovered));

    /// <summary>Adds the listed discarded detections the detector was sure of as holds, as one revertable step.</summary>
    [HttpPost("add-detections")]
    [ProducesResponseType<LookOverBulkAnswered>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> AddDetections(Guid wallId, [FromBody] LookOverBulkRequest? body) =>
        BulkAsync(wallId, "lookover.add-detections", body, ids => lookOver.AddDetectionsAsync(wallId, ids));

    /// <summary>The pixel size of a panel's photo (404 when it does not decode), for judging a tap as the page does.</summary>
    [HttpGet("panel-size")]
    [ProducesResponseType<LookOverPanelSize>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> PanelSize(Guid wallId, [FromQuery] Guid panelId) =>
        PersonalAsync(wallId, async () =>
        {
            await MayLookOverAsync(wallId);
            return await lookOver.GetPanelPhotoSizeAsync(wallId, panelId) is var (width, height)
                ? Ok(new LookOverPanelSize(width, height))
                : NotFound(new ApiErrorResponse("That panel has no photo to measure."));
        });

    private Task<IActionResult> BulkAsync(
        Guid wallId, string action, LookOverBulkRequest? body, Func<IReadOnlyCollection<Guid>, Task<LookOverBulkResult>> bulk)
    {
        if (body?.FindingIds is not { Count: > 0 } ids)
        {
            return Refused("Send the findingIds you showed; only those that still qualify are acted on.");
        }

        return PersonalAsync(wallId, () => audit.RunAsync(User, wallId, action, async () =>
        {
            await MayLookOverAsync(wallId);
            var result = await bulk(ids);
            return Ok(new LookOverBulkAnswered(result, await lookOver.GetStateAsync(wallId)));
        }));
    }

    /// <summary>Refuses a caller who may not look over the wall like a missing right (the reads' rule).</summary>
    private async Task MayLookOverAsync(Guid wallId)
    {
        if (await lookOver.GetStateAsync(wallId) is not { CanLookOver: true })
        {
            throw new UnauthorizedAccessException($"The key's owner may not look over wall {wallId}.");
        }
    }

    private Task<IActionResult> PersonalAsync(Guid wallId, Func<Task<IActionResult>> call) =>
        User.IsWritablePersonalKey()
            ? RunAsync(wallId, call)
            : Task.FromResult<IActionResult>(StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(WallRefreshApiController.PersonalKeyOnly)));

    private static Task<IActionResult> Refused(string message) =>
        Task.FromResult<IActionResult>(new BadRequestObjectResult(new ApiErrorResponse(message)));
}
