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
/// "Use Kiosk mode on this wall" in the companion app: whether the wall's tablet lists the caller, so that they can be picked there,
/// and the PIN that guards it. Everybody decides for themselves alone (<see cref="IKioskService"/>).
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Only who is on the wall's member list; anybody else, somebody with a role in its gym alone
/// included, gets 404. The PIN is stored as a hash and is in no answer.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/kiosk/me")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceKioskPresenceController(
    IKioskService kiosk,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>The answer for somebody who is not on the wall's member list.</summary>
    public const string MembersOnlyMessage = "Only members of this wall can use its kiosk.";

    /// <summary>The answer for a body that says neither or both. Leaving the PIN out never takes one away.</summary>
    public const string PinOrNoneMessage = "Send a pin of 4 to 8 digits, or withoutPin: true.";

    /// <summary>Whether the wall's tablet lists the caller, and whether picking them takes a PIN.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceKioskPresence>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid wallId, CancellationToken ct) =>
        AsMemberAsync(wallId, presence => Task.FromResult<IActionResult>(Ok(presence)), ct);

    /// <summary>Lists the caller on the wall's tablet, or changes their PIN there.</summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Put(Guid wallId, [FromBody] DeviceKioskPresenceRequest? body, CancellationToken ct)
    {
        var pin = body?.Pin?.Trim();
        if (string.IsNullOrEmpty(pin) != (body?.WithoutPin == true))
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, PinOrNoneMessage);
        }

        return await AsMemberAsync(
            wallId,
            async _ =>
            {
                await kiosk.ConsentAsync(wallId, pin);
                return NoContent();
            },
            ct);
    }

    /// <summary>Takes the caller off the wall's tablet and forgets their PIN there; 204 also when they were not listed.</summary>
    [HttpDelete]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Delete(Guid wallId, CancellationToken ct) =>
        AsMemberAsync(
            wallId,
            async _ =>
            {
                await kiosk.RevokeConsentAsync(wallId);
                return NoContent();
            },
            ct);

    private async Task<IActionResult> AsMemberAsync(Guid wallId, Func<DeviceKioskPresence, Task<IActionResult>> action, CancellationToken ct)
    {
        try
        {
            var user = await currentUser.GetCurrentUserAsync();
            await using var db = await contexts.CreateDbContextAsync(ct);
            var presence = await db.WallMembers.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.WallId == wallId && m.UserId == user.Id)
                .Select(m => new DeviceKioskPresence(m.KioskConsentedAt != null, m.KioskConsentedAt != null && m.KioskPinHash != null))
                .FirstOrDefaultAsync(ct);
            return presence is null
                ? DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, MembersOnlyMessage)
                : await action(presence);
        }
        catch (UserFacingException ex)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, ex.Message);
        }
        catch (KioskRestrictedException ex)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, ex.Message);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
    }
}
