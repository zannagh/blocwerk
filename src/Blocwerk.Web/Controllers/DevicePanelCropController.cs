// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services.PanelCrop;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The wall page's panel photo crop for the companion app, through the crop tool's own calls on
/// <see cref="IPanelCropService"/>: the panel's crop, what a crop would cut off, cropping (holds outside the crop are only
/// removed once the caller confirms them) and undoing the crop.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Wall admins only, as on the web: anyone who is not a member (and an unknown
/// wall) gets a bare 404, a member without the role 403 <c>{ message }</c>. A rectangle is relative to the photo as
/// shown now, every side 0..1; a bad one is 400. A panel that cannot be cropped (not live, superseded, not cropped for
/// an undo) is 409 <c>{ message }</c>, an unknown panel 404.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/panels/{panelId:guid}/crop")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DevicePanelCropController(
    IPanelCropService crops,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>The refusal for a panel the service does not find.</summary>
    public const string PanelNotFound = "Panel not found.";

    /// <summary>The crop service's refusals the web shows as they are; any other failure is not echoed.</summary>
    internal static readonly IReadOnlySet<string> Refusals = new HashSet<string>(StringComparer.Ordinal)
    {
        "Only a live panel photo can be cropped.",
        "This panel photo has been replaced by a newer one; crop the current photo instead.",
        "A wall update is in progress; finish or discard it before cropping a panel photo.",
        "This panel photo is not cropped.",
    };

    /// <summary>Whether the panel photo is cropped, to what, and its photo revision.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<PanelCropState>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<PanelCropState>> Get(Guid wallId, Guid panelId, CancellationToken ct) =>
        ForAdminAsync<PanelCropState>(wallId, ct, async () =>
            await crops.GetStateAsync(wallId, panelId, ct) is { } state ? state : throw new InvalidOperationException(PanelNotFound));

    /// <summary>What cropping to the rectangle would remove (holds and the boulders on them). Changes nothing.</summary>
    [HttpPost("preview")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<PanelCropPreview>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<PanelCropPreview>> Preview(Guid wallId, Guid panelId, [FromBody] DevicePanelCropRequest? body, CancellationToken ct) =>
        body?.Rect() is { } rect
            ? ForAdminAsync<PanelCropPreview>(wallId, ct, () => crops.PreviewAsync(wallId, panelId, rect, ct))
            : Task.FromResult<ActionResult<PanelCropPreview>>(BadRequest(new ApiErrorResponse(DevicePanelCropRequest.Shape)));

    /// <summary>
    /// Crops the panel photo. When the crop cuts off holds and <c>confirmRemovals</c> is not true, nothing is written and
    /// the answer is <c>applied: false</c> with the preview to confirm.
    /// </summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<PanelCropResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<PanelCropResult>> Crop(Guid wallId, Guid panelId, [FromBody] DevicePanelCropRequest? body, CancellationToken ct) =>
        body?.Rect() is { } rect
            ? ForAdminAsync<PanelCropResult>(wallId, ct, () => crops.CropAsync(wallId, panelId, rect, body!.ConfirmRemovals, ct))
            : Task.FromResult<ActionResult<PanelCropResult>>(BadRequest(new ApiErrorResponse(DevicePanelCropRequest.Shape)));

    /// <summary>Restores the original photo and maps the panel's holds back onto it.</summary>
    [HttpDelete]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<PanelCropResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<PanelCropResult>> Undo(Guid wallId, Guid panelId, CancellationToken ct) =>
        ForAdminAsync<PanelCropResult>(wallId, ct, () => crops.UndoAsync(wallId, panelId, ct));

    private async Task<ActionResult<T>> ForAdminAsync<T>(Guid wallId, CancellationToken ct, Func<Task<T>> call)
    {
        if (DeviceWallRefusal.UnlessAdmin(await WallCaller.ReadAsync(contexts, currentUser, wallId, ct)) is { } refused)
        {
            return (ActionResult)refused;
        }

        try
        {
            return Ok(await call());
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new ApiErrorResponse(ex.Message));
        }
        catch (InvalidOperationException ex) when (ex.Message == PanelNotFound)
        {
            return NotFound(new ApiErrorResponse(PanelNotFound));
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } answer)
        {
            return (ActionResult)answer;
        }
        catch (InvalidOperationException ex) when (Refusals.Contains(ex.Message))
        {
            return Conflict(new ApiErrorResponse(ex.Message));
        }
    }
}
