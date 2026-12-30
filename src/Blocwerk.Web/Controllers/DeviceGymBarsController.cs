// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Barring people from a gym's sections in the companion app, for the gym's admins alone.</summary>
/// <remarks>
/// A linked device key only, never cached. A bar starts from what somebody left and has a number: no route takes an account or answers
/// with one, and barring somebody twice is answered like the first time (<see cref="IGymBarService"/>).
/// </remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/bars")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymBarsController(IGymBarService bars) : ControllerBase
{
    /// <summary>The message of a 400 for a body that names nothing somebody can be barred for.</summary>
    public const string BodyMessage = "kind (Comment, BetaVideo, Boulder, DisputeMessage) and targetId are required.";

    /// <summary>Who is barred, the latest first.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceGymBar>>(StatusCodes.Status200OK)]
    public Task<IActionResult> List(Guid gymId, CancellationToken ct) =>
        RunAsync(async () => Ok((await bars.ListAsync(gymId, ct)).Select(DeviceGymBar.From).ToList()));

    /// <summary>Bars whoever wrote the comment or message, uploaded the clip or added the boulder.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Bar(Guid gymId, [FromBody] DeviceGymBarRequest? body, CancellationToken ct) =>
        body?.TargetId is not { } targetId || Kind(body.Kind) is not { } kind
            ? DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, BodyMessage)
            : await RunAsync(async () =>
            {
                await bars.BarAsync(gymId, kind, targetId, ct);
                return NoContent();
            });

    /// <summary>Lifts a bar, also one that is lifted already. What was taken down stays away.</summary>
    [HttpDelete("{barId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Lift(Guid gymId, Guid barId, CancellationToken ct) =>
        RunAsync(async () =>
        {
            await bars.LiftAsync(gymId, barId, ct);
            return NoContent();
        });

    /// <summary>Deletes all the comments, clips, ratings and grade votes of somebody barred there and takes down the boulders they added.</summary>
    [HttpPost("{barId:guid}/take-down")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGymTakenDown>(StatusCodes.Status200OK)]
    public Task<IActionResult> TakeDown(Guid gymId, Guid barId, CancellationToken ct) =>
        RunAsync(async () => Ok(new DeviceGymTakenDown(await bars.TakeDownAsync(gymId, barId, ct))));

    private static Task<IActionResult> RunAsync(Func<Task<IActionResult>> action) =>
        ModerationAnswers.RunAsync(action, GymBarService.NotAllowed);

    // By its name, never by its number, and only what stands in a section.
    private static ReportTargetKind? Kind(string? name) => name?.ToLowerInvariant() switch
    {
        "comment" => ReportTargetKind.Comment,
        "betavideo" => ReportTargetKind.BetaVideo,
        "boulder" => ReportTargetKind.Boulder,
        "disputemessage" => ReportTargetKind.DisputeMessage,
        _ => null,
    };
}
