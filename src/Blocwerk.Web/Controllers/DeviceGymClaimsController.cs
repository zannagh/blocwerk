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
/// Claiming a gym from the companion app (<see cref="IGymClaimService"/>): the caller's own claims only. Deciding them has no
/// route here.
/// </summary>
/// <remarks>A linked device key only, never cached. Refusals answer as <see cref="GymAnswers"/> says.</remarks>
[ApiController]
[Route("api/v1/gyms")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymClaimsController(IGymClaimService claims) : ControllerBase
{
    private const string AccountRefused = "This account can't claim gyms.";

    private const string RelationMessage = "relation must be Climber, Staff or Operator.";

    /// <summary>The caller's own claims, newest first.</summary>
    [HttpGet("claims")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGymClaimList>(StatusCodes.Status200OK)]
    public Task<IActionResult> Mine(CancellationToken ct) =>
        GymAnswers.RunAsync(async () => Ok(new DeviceGymClaimList((await claims.MineAsync(ct)).Select(DeviceGymClaim.From))), AccountRefused);

    /// <summary>Claims a gym; an app admin decides.</summary>
    [HttpPost("{gymId:guid}/claims")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGymClaim>(StatusCodes.Status201Created)]
    public Task<IActionResult> Claim(Guid gymId, [FromBody] DeviceGymClaimBody? body)
    {
        // By name only: Enum.TryParse would also take numbers and comma-joined names.
        var name = Enum.GetNames<GymRelation>().FirstOrDefault(n => string.Equals(n, body?.Relation, StringComparison.OrdinalIgnoreCase));
        if (body is null || name is null)
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, RelationMessage));
        }

        var draft = new GymClaimDraft(gymId, Enum.Parse<GymRelation>(name), body.Reason);

        // Not the request's token: the claim is saved before the app admins are told, and a phone that goes away in between
        // must not keep it from them.
        return GymAnswers.RunAsync(
            async () => StatusCode(StatusCodes.Status201Created, DeviceGymClaim.From(await claims.ClaimAsync(draft, CancellationToken.None))),
            AccountRefused);
    }

    /// <summary>Takes one of the caller's waiting claims back.</summary>
    [HttpDelete("claims/{claimId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Withdraw(Guid claimId, CancellationToken ct) =>
        GymAnswers.RunAsync(
            async () =>
            {
                await claims.WithdrawAsync(claimId, ct);
                return NoContent();
            },
            AccountRefused);
}
