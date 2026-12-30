// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Plan;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>A gym's setting plan for the companion app: everybody who reads the gym reads it, who runs the gym changes it.</summary>
/// <remarks>
/// A linked device key only, never cached; reads count in the key's sync limit, writes in its write limit. The service decides who may; refusals answer as
/// <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/setting-plan")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymSettingPlanController(ISettingPlanService plans) : ControllerBase
{
    /// <summary>The message of a 400 for dates that name no section or no day.</summary>
    public const string DatesMessage = "sectionIds and day are required.";

    /// <summary>The message of a 400 for a removal that names no section.</summary>
    public const string SectionsMessage = "sectionIds is required.";

    /// <summary>The plan: every open section with its date.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<GymSettingPlan>(StatusCodes.Status200OK)]
    public Task<IActionResult> Read(Guid gymId, CancellationToken ct = default) =>
        GymAnswers.RunAsync(
            async () => await plans.ReadAsync(gymId, suggest: true, ct) is { } plan
                ? Ok(plan)
                : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, GymService.NotFoundMessage),
            SettingPlanService.NotAllowed);

    /// <summary>Sets the day of the next reset for one or several sections.</summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceSettingDatesAnswer>(StatusCodes.Status200OK)]
    public Task<IActionResult> Set(Guid gymId, [FromBody] DeviceSettingDatesRequest? body, CancellationToken ct = default) =>
        body is not { SectionIds: { Count: > 0 } ids, Day: { } day }
            ? Refuse(DatesMessage)
            : GymAnswers.RunAsync(
                async () => Ok(new DeviceSettingDatesAnswer(await plans.SetAsync(gymId, ids, day, body.FinishBy, body.TimeZone, ct))),
                SettingPlanService.NotAllowed);

    /// <summary>Takes the date off sections.</summary>
    [HttpPost("clear")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Clear(Guid gymId, [FromBody] DeviceSettingSectionsRequest? body, CancellationToken ct = default) =>
        body?.SectionIds is not { Count: > 0 } ids ? Refuse(SectionsMessage) : ChangeAsync(() => plans.ClearAsync(gymId, ids, ct));

    /// <summary>Sets by when the gym usually has finished setting; a null takes the default.</summary>
    [HttpPut("usual-finish")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> UsualFinish(Guid gymId, [FromBody] DeviceSettingFinishRequest? body, CancellationToken ct = default) =>
        ChangeAsync(() => plans.SetUsualFinishAsync(gymId, body?.FinishBy, ct));

    private static Task<IActionResult> Refuse(string message) =>
        Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, message));

    private Task<IActionResult> ChangeAsync(Func<Task> change) =>
        GymAnswers.RunAsync(
            async () =>
            {
                await change();
                return NoContent();
            },
            SettingPlanService.NotAllowed);
}
