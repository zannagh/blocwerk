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
/// A wall admin's moderation in the app: the wall's report queue (without the reporter, and without reports about the
/// wall's own admins), dismissing or acting on a report, and deleting any comment on the wall. Beta videos are deleted on
/// their own route, which admits wall admins too.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. A wall the caller is not a member of answers 404; a member without the role
/// gets 403 <c>{ message }</c>.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceWallModerationController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IContentReportService reports,
    ICommentService comments) : ControllerBase
{
    /// <summary>The wall's reports, newest first: <c>?status=open</c> (the default) or <c>all</c>.</summary>
    [HttpGet("reports")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceContentReport>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid wallId, [FromQuery] string? status, CancellationToken ct)
    {
        if (ModerationAnswers.OpenOnly(status) is not { } openOnly)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "status must be open or all.");
        }

        return await AsAdminAsync(wallId, ct, async () =>
            Ok((await reports.ListAsync(wallId, openOnly, ct)).Select(DeviceContentReport.From)));
    }

    /// <summary>Closes a report without action.</summary>
    [HttpPost("reports/{reportId:guid}/dismiss")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceContentReport>(StatusCodes.Status200OK)]
    public Task<IActionResult> Dismiss(Guid wallId, Guid reportId, CancellationToken ct) =>
        AsAdminAsync(wallId, ct, async () => Ok(DeviceContentReport.From(await reports.DismissAsync(wallId, reportId, ct))));

    /// <summary>Removes the reported comment, clip or photo and closes the reports on it.</summary>
    [HttpPost("reports/{reportId:guid}/remove")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceContentReport>(StatusCodes.Status200OK)]
    public Task<IActionResult> Remove(Guid wallId, Guid reportId, CancellationToken ct) =>
        AsAdminAsync(wallId, ct, async () => Ok(DeviceContentReport.From(await reports.RemoveAsync(wallId, reportId, ct))));

    /// <summary>Deletes a comment on the wall: the author's own, or anyone's for a wall admin.</summary>
    [HttpDelete("comments/{commentId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteComment(Guid wallId, Guid commentId, CancellationToken ct)
    {
        var caller = await CallerAsync(wallId, ct);
        if (caller is not { IsMember: true })
        {
            return NotFound();
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        var author = await db.BoulderComments.IgnoreQueryFilters()
            .Where(c => c.Id == commentId && c.Boulder.WallId == wallId)
            .Select(c => (Guid?)c.UserId)
            .FirstOrDefaultAsync(ct);
        if (author is null)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Comment not found");
        }

        if (author != caller.UserId && !caller.IsAdmin)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, DeviceWallRefusal.AdminsOnly);
        }

        return await ModerationAnswers.RunAsync(async () =>
        {
            await comments.DeleteCommentAsync(commentId);
            return NoContent();
        });
    }

    private async Task<IActionResult> AsAdminAsync(Guid wallId, CancellationToken ct, Func<Task<IActionResult>> action) =>
        DeviceWallRefusal.UnlessAdmin(await CallerAsync(wallId, ct)) ?? await ModerationAnswers.RunAsync(action);

    private async Task<WallCaller?> CallerAsync(Guid wallId, CancellationToken ct)
    {
        try
        {
            return await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
