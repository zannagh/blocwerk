// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Suggesting a gym from the companion app (<see cref="IGymRequestService"/>): the caller's own requests only. Deciding
/// them has no route here.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Reads take the key's sync limit, writes its write limit. Refusals answer as
/// <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/gyms/requests")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymRequestsController(IGymRequestService requests) : ControllerBase
{
    private const string AccountRefused = "This account can't suggest gyms.";

    private const string RelationMessage = "relation must be Climber, Staff or Operator.";

    /// <summary>The caller's own suggestions, newest first.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    public Task<IActionResult> Mine(CancellationToken ct) =>
        GymAnswers.RunAsync(async () => Ok(new { requests = (await requests.MineAsync(ct)).Select(DeviceGymSuggestion.From) }), AccountRefused);

    /// <summary>Suggests a gym; an app admin decides.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Ask([FromBody] DeviceGymSuggestionRequest? body)
    {
        // By name only: Enum.TryParse would also take numbers and comma-joined names.
        var name = Enum.GetNames<GymRelation>().FirstOrDefault(n => string.Equals(n, body?.Relation, StringComparison.OrdinalIgnoreCase));
        if (body is null || name is null)
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, RelationMessage));
        }

        var draft = new GymRequestDraft(body.Name, body.Address, body.Website, Enum.Parse<GymRelation>(name), body.Reason);

        // Not the request's token: the suggestion is saved before the app admins are told, and a phone that goes away in
        // between must not keep it from them.
        return GymAnswers.RunAsync(
            async () => StatusCode(StatusCodes.Status201Created, DeviceGymSuggestion.From(await requests.AskAsync(draft, CancellationToken.None))),
            AccountRefused);
    }

    /// <summary>Takes one of the caller's waiting suggestions back.</summary>
    [HttpDelete("{requestId:guid}")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Withdraw(Guid requestId, CancellationToken ct) =>
        GymAnswers.RunAsync(
            async () =>
            {
                await requests.WithdrawAsync(requestId, ct);
                return NoContent();
            },
            AccountRefused);
}
