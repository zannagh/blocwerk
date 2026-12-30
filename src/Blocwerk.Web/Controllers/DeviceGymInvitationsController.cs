// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Inviting people to help run a gym from the companion app, and answering such an invitation.</summary>
/// <remarks>
/// A linked device key only, never cached. <see cref="IGymInvitationService"/> decides who invites; refusals answer as
/// <see cref="GymAnswers"/> says. Opening an invitation changes nothing, only accepting it does.
/// </remarks>
[ApiController]
[Route("api/v1/gyms")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymInvitationsController(IGymInvitationService invitations, BlocwerkSettings settings) : ControllerBase
{
    /// <summary>The unanswered invitations whose link still works in time; the gym's admins only.</summary>
    [HttpGet("{gymId:guid}/invitations")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceGymInvitation>>(StatusCodes.Status200OK)]
    public Task<IActionResult> List(Guid gymId, CancellationToken ct) =>
        GymAnswers.RunAsync(async () => Ok((await invitations.InvitationsAsync(gymId, ct)).Select(DeviceGymInvitation.From).ToList()));

    /// <summary>Makes an invitation and answers its link, this once; the gym's admins only.</summary>
    [HttpPost("{gymId:guid}/invitations")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGymInvitationLink>(StatusCodes.Status200OK)]
    public Task<IActionResult> Invite(Guid gymId, [FromBody] DeviceGymInvitationRequest? body, CancellationToken ct) =>
        !Enum.TryParse<GymRole>(body?.Role, ignoreCase: true, out var role) || int.TryParse(body?.Role, out _)
            ? Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "role must be Admin or Moderator."))
            : GymAnswers.RunAsync(async () =>
            {
                var made = await invitations.InviteAsync(gymId, role, ct);
                var url = GymInvitationPage.Link(PublicBaseUrl.Of(settings, Request) + "/", made.Token);
                return Ok(new DeviceGymInvitationLink(made.Token, url, made.ExpiresAt));
            });

    /// <summary>Takes an invitation back, also one that is gone already; the gym's admins only.</summary>
    [HttpDelete("{gymId:guid}/invitations/{invitationId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Withdraw(Guid gymId, Guid invitationId, CancellationToken ct) =>
        GymAnswers.RunAsync(async () =>
        {
            await invitations.WithdrawInvitationAsync(gymId, invitationId, ct);
            return NoContent();
        });

    /// <summary>What an invitation offers the caller; 404 when its link does not work, or not for them. Changes nothing.</summary>
    [HttpPost("invitations/open")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGymInvitationOffer>(StatusCodes.Status200OK)]
    public Task<IActionResult> Open([FromBody] DeviceGymInvitationTokenRequest? body, CancellationToken ct) =>
        GymAnswers.RunOwnAsync(async () => await invitations.InvitationAsync(body?.Token ?? string.Empty, ct) is { } offer
            ? Ok(DeviceGymInvitationOffer.From(offer))
            : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, GymService.InvitationGoneMessage));

    /// <summary>Accepts an invitation: the caller helps run the gym from now on, and the link is used up.</summary>
    [HttpPost("invitations/accept")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGymJoined>(StatusCodes.Status200OK)]
    public Task<IActionResult> Accept([FromBody] DeviceGymInvitationTokenRequest? body, CancellationToken ct) =>
        GymAnswers.RunOwnAsync(async () => Ok(new DeviceGymJoined(await invitations.AcceptInvitationAsync(body?.Token ?? string.Empty, ct))));
}
