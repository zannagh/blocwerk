// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The installation's moderation for app admins in the app: every report but those about the caller (with the reporter),
/// dismissing or acting on one, and suspending or unsuspending an account (<see cref="IUserSuspensionService"/>).
/// </summary>
/// <remarks>
/// A linked device key only, never cached. The services decide the role against the database; anyone else gets 403
/// <c>{ message }</c>.
/// </remarks>
[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceAdminModerationController(IContentReportService reports, IUserSuspensionService suspensions) : ControllerBase
{
    /// <summary>Every report except those about the caller, newest first: <c>?status=open</c> (the default) or <c>all</c>.</summary>
    [HttpGet("reports")]
    [DeviceKeySyncRateLimit]
    public async Task<IActionResult> List([FromQuery] string? status, CancellationToken ct)
    {
        if (ModerationAnswers.OpenOnly(status) is not { } openOnly)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "status must be open or all.");
        }

        return await ModerationAnswers.RunAsync(async () =>
            Ok((await reports.ListAsync(null, openOnly, ct)).Select(DeviceContentReport.From)));
    }

    /// <summary>Closes a report without action.</summary>
    [HttpPost("reports/{reportId:guid}/dismiss")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Dismiss(Guid reportId, CancellationToken ct) =>
        ModerationAnswers.RunAsync(async () => Ok(DeviceContentReport.From(await reports.DismissAsync(null, reportId, ct))));

    /// <summary>Removes the reported comment, clip or photo and closes the reports on it.</summary>
    [HttpPost("reports/{reportId:guid}/remove")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Remove(Guid reportId, CancellationToken ct) =>
        ModerationAnswers.RunAsync(async () => Ok(DeviceContentReport.From(await reports.RemoveAsync(null, reportId, ct))));

    /// <summary>Suspends an account: it can no longer sign in, and its sessions and keys stop working.</summary>
    [HttpPost("users/{userId:guid}/suspend")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Suspend(Guid userId, CancellationToken ct) =>
        ModerationAnswers.RunAsync(async () =>
        {
            await suspensions.SuspendAsync(userId, ct);
            return NoContent();
        });

    /// <summary>Lifts a suspension.</summary>
    [HttpPost("users/{userId:guid}/unsuspend")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Unsuspend(Guid userId, CancellationToken ct) =>
        ModerationAnswers.RunAsync(async () =>
        {
            await suspensions.UnsuspendAsync(userId, ct);
            return NoContent();
        });
}
