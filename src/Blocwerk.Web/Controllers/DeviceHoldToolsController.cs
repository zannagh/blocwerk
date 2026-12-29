// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The hold editor's merge and split tools for the companion app, through the editor's own calls on
/// <see cref="IHoldMergeSplitService"/>: preview and merge two holds that are really one, preview and cut one hold that
/// is really two along a stroke, and undo either. Each write is one journal batch; its <c>batchId</c> undoes it.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. The hold editors (owner, wall admins and moderators), as on the web: anyone
/// who is not a member (and an unknown wall) gets a bare 404, a member without the role 403 <c>{ message }</c>. A tool the
/// service refuses (holds on different photos, a cut that misses, a gone hold) is 400 <c>{ message }</c>.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/holds")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeyWriteRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceHoldToolsController(
    IHoldMergeSplitService tools,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>The refusal for a member who may not edit holds.</summary>
    public const string EditorsOnly = "Only the wall's admins and moderators can edit holds.";

    /// <summary>What merging the two holds would look like, and which one should stay. Changes nothing.</summary>
    [HttpPost("merge/preview")]
    [ProducesResponseType<HoldMergePreview>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<HoldMergePreview>> PreviewMerge(Guid wallId, [FromBody] DeviceHoldPairRequest? body, CancellationToken ct) =>
        body is { FirstId: { } first, SecondId: { } second }
            ? ForEditorAsync<HoldMergePreview>(wallId, ct, () => tools.PreviewMergeAsync(wallId, first, second, ct))
            : Missing<HoldMergePreview>("Send firstId and secondId: the two holds.");

    /// <summary>Merges <c>secondId</c> into <c>firstId</c> (the one that stays: the preview's suggestion, or the caller's pick).</summary>
    [HttpPost("merge")]
    [ProducesResponseType<HoldToolResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<HoldToolResult>> Merge(Guid wallId, [FromBody] DeviceHoldPairRequest? body, CancellationToken ct) =>
        body is { FirstId: { } kept, SecondId: { } removed }
            ? ForEditorAsync<HoldToolResult>(wallId, ct, () => tools.MergeAsync(wallId, kept, removed, ct))
            : Missing<HoldToolResult>("Send firstId (the hold that stays) and secondId (the hold merged into it).");

    /// <summary>What cutting the hold along the stroke would do; a cut that does not work says why in <c>refusal</c>.</summary>
    [HttpPost("{holdId:guid}/split/preview")]
    [ProducesResponseType<HoldSplitPreview>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<HoldSplitPreview>> PreviewSplit(Guid wallId, Guid holdId, [FromBody] DeviceHoldSplitRequest? body, CancellationToken ct) =>
        body?.Stroke is { Count: >= 2 and <= DeviceHoldSplitRequest.MaxStrokePoints } stroke
            ? ForEditorAsync<HoldSplitPreview>(wallId, ct, () => tools.PreviewSplitAsync(wallId, holdId, stroke, ct))
            : Missing<HoldSplitPreview>(DeviceHoldSplitRequest.StrokeShape);

    /// <summary>
    /// Cuts the hold in two; <c>bouldersOnSmallerPart</c> move to the new, smaller part, and the panel links go with the
    /// smaller part when <c>panelLinksToSmaller</c> says so (left out: with the part most boulders use).
    /// </summary>
    [HttpPost("{holdId:guid}/split")]
    [ProducesResponseType<HoldToolResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<HoldToolResult>> Split(Guid wallId, Guid holdId, [FromBody] DeviceHoldSplitRequest? body, CancellationToken ct) =>
        body?.Stroke is { Count: >= 2 and <= DeviceHoldSplitRequest.MaxStrokePoints } stroke
            ? ForEditorAsync<HoldToolResult>(wallId, ct, () =>
                tools.SplitAsync(wallId, holdId, stroke, body!.BouldersOnSmallerPart ?? [], body.PanelLinksToSmaller, ct))
            : Missing<HoldToolResult>(DeviceHoldSplitRequest.StrokeShape);

    /// <summary>Undoes a merge or split of this wall, by the <c>batchId</c> it answered.</summary>
    [HttpPost("tools/{batchId:guid}/undo")]
    [ProducesResponseType<ChangeJournalRevertResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<ChangeJournalRevertResult>> Undo(Guid wallId, Guid batchId, CancellationToken ct) =>
        ForEditorAsync<ChangeJournalRevertResult>(wallId, ct, () => tools.UndoAsync(wallId, batchId, ct));

    private static Task<ActionResult<T>> Missing<T>(string message) =>
        Task.FromResult<ActionResult<T>>(new BadRequestObjectResult(new ApiErrorResponse(message)));

    private async Task<ActionResult<T>> ForEditorAsync<T>(Guid wallId, CancellationToken ct, Func<Task<T>> call)
    {
        var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        if (caller is not { IsMember: true })
        {
            return NotFound();
        }

        if (!caller.CanEditHolds)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(EditorsOnly));
        }

        try
        {
            return Ok(await call());
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } answer)
        {
            return (ActionResult)answer;
        }
    }
}
