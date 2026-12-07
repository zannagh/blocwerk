// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The wall settings' "Register a tablet" for the companion app: approve the six-digit code a kiosk tablet shows, for the
/// wall in the route, through the web's own routine (<see cref="KioskPairingApprover.ApproveAsync"/>, which mints the
/// wall's kiosk key and checks the caller administers the wall). The code is throttled per caller and per code exactly as
/// on the web (<see cref="KioskThrottleRegistry.PairingGuessScopes"/>), since six digits are guessable.
/// </summary>
/// <remarks>
/// A linked device key only, per-key write limit, never cached. Members only: anyone else (and an unknown wall) gets a
/// bare 404; a member who does not administer the wall 403 <c>{ message }</c>. An unknown, expired or already approved
/// code is one 404 <c>{ message }</c> (which of them must not leak), and counts as a guess; too many guesses are 429.
/// The tablet's key is never in an answer: the tablet picks its registration up itself.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/kiosk/pairings")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeyWriteRateLimit]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceKioskPairingController(
    KioskPairingApprover approver,
    KioskPairingRegistry pairings,
    KioskThrottleRegistry throttle,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>The answer for a code that cannot be used, whatever the reason (the web's wording).</summary>
    public const string UnavailableMessage = "That code didn't work. Check the digits on the tablet, or ask it for a fresh code.";

    /// <summary>The answer while the caller or the code is throttled.</summary>
    public const string ThrottledMessage = "Too many attempts. Wait a moment and try again.";

    /// <summary>The answer for a member who does not administer the wall.</summary>
    public const string NotAuthorisedMessage = "You can't register a tablet to this wall.";

    /// <summary>Approves the tablet showing <c>code</c> for this wall. 204; the tablet then sets itself up.</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Approve(Guid wallId, [FromBody] DeviceKioskPairingRequest? body, CancellationToken ct)
    {
        var code = body?.Code?.Trim();
        if (string.IsNullOrEmpty(code))
        {
            return Refused(StatusCodes.Status400BadRequest, "Send the code the tablet shows.");
        }

        var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        if (caller is not { IsMember: true })
        {
            return NotFound();
        }

        if (!caller.IsAdmin)
        {
            return Refused(StatusCodes.Status403Forbidden, NotAuthorisedMessage);
        }

        var scopes = KioskThrottleRegistry.PairingGuessScopes(caller.UserId, code);
        if (throttle.IsLocked(scopes))
        {
            return Refused(StatusCodes.Status429TooManyRequests, ThrottledMessage);
        }

        if (pairings.TryFindByCode(code) is not { Status: KioskPairingStatus.Pending } pairing)
        {
            throttle.RegisterFailure(scopes);
            return Refused(StatusCodes.Status404NotFound, UnavailableMessage);
        }

        switch (await approver.ApproveAsync(pairing.Id, wallId, ct))
        {
            case KioskPairingApprovalResult.Approved:
                throttle.Reset(scopes);
                return NoContent();
            case KioskPairingApprovalResult.NotAuthorised:
                return Refused(StatusCodes.Status403Forbidden, NotAuthorisedMessage);
            default:
                throttle.RegisterFailure(scopes);
                return Refused(StatusCodes.Status404NotFound, UnavailableMessage);
        }
    }

    private static ObjectResult Refused(int status, string message) => DeviceWallRefusal.Refused(status, message);
}
