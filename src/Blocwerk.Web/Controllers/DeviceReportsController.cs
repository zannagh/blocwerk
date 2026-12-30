// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The app's "Report" action on a comment, beta video, gallery photo, boulder, person, request to join a wall or gym (<see cref="IContentReportService"/>).
/// The report reaches the wall's admins and the app admins; the person reported is never told who reported them.
/// </summary>
/// <remarks>
/// A linked device key only, never cached, in the per-key write bucket; at most
/// <see cref="ContentReportService.DailyLimit"/> reports a day per account (429 beyond). The signed-out demo has no
/// account and therefore no report: the app offers a mail to the operator there.
/// </remarks>
[ApiController]
[Route("api/v1/reports")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceReportsController(IContentReportService reports) : ControllerBase
{
    /// <summary>Files a report; a second report of the same thing while the first is open answers the first.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceFiledReport>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] DeviceReportRequest? body, CancellationToken ct)
    {
        if (body?.TargetId is not { } targetId
            || !Enum.TryParse<ReportTargetKind>(body.Kind, ignoreCase: true, out var kind) || int.TryParse(body.Kind, out _)
            || !Enum.TryParse<ReportReason>(body.Reason, ignoreCase: true, out var reason) || int.TryParse(body.Reason, out _))
        {
            return DeviceWallRefusal.Refused(
                StatusCodes.Status400BadRequest,
                "kind (Comment, BetaVideo, GalleryImage, Boulder, Person, AccessRequest, Gym), targetId and reason (Offensive, Sexual, Violence, Spam, PrivateData, Other) are required.");
        }

        return await ModerationAnswers.RunAsync(async () =>
        {
            var report = await reports.FileAsync(new ContentReportRequest(kind, targetId, body.WallId, reason, body.Note), ct);
            return StatusCode(StatusCodes.Status201Created, new DeviceFiledReport(report.Id, report.Status.ToString()));
        });
    }
}
