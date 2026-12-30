// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>The reports from a gym's sections in the companion app, for the gym's admins and moderators.</summary>
/// <remarks>
/// A linked device key only, never cached. <see cref="IGymReportService"/> decides who may and leaves out who reported and whose it is;
/// a gym that is not there is refused as one the caller does not run.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/reports")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymReportsController(IGymReportService reports, IGymBarService bars) : ControllerBase
{
    /// <summary>The reports, newest first: <c>?status=open</c> (the default) or <c>all</c>.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceGymReport>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid gymId, [FromQuery] string? status, CancellationToken ct) =>
        ModerationAnswers.OpenOnly(status) is not { } openOnly
            ? DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "status must be open or all.")
            : await ModerationAnswers.RunAsync(
                async () => Ok((await reports.ListAsync(gymId, openOnly, ct)).Select(DeviceGymReport.From).ToList()),
                GymReportService.NotAllowed);

    /// <summary>Closes a report and leaves what was reported.</summary>
    [HttpPost("{reportId:guid}/dismiss")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Dismiss(Guid gymId, Guid reportId, CancellationToken ct) =>
        DoneAsync(() => reports.DismissAsync(gymId, reportId, ct), GymReportService.NotAllowed);

    /// <summary>Deletes the reported comment or clip, or takes the boulder down, and closes every open report on it.</summary>
    [HttpPost("{reportId:guid}/remove")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Remove(Guid gymId, Guid reportId, CancellationToken ct) =>
        DoneAsync(() => reports.RemoveAsync(gymId, reportId, ct), GymReportService.NotAllowed);

    /// <summary>Bars whoever the report is about from the gym's sections, also once it is closed; the gym's admins only.</summary>
    [HttpPost("{reportId:guid}/bar")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Bar(Guid gymId, Guid reportId, CancellationToken ct) =>
        DoneAsync(() => bars.BarByReportAsync(gymId, reportId, ct), GymBarService.NotAllowed);

    private static Task<IActionResult> DoneAsync(Func<Task> action, string refusal) => ModerationAnswers.RunAsync(
        async () =>
        {
            await action();
            return new NoContentResult();
        },
        refusal);
}
