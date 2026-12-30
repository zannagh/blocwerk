// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Apns;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The companion app's Apple push token: <c>PUT /api/v1/me/devices/apns</c> stores it for the calling device key (a new
/// token replaces the old one), <c>DELETE</c> removes it (sign-out). Works whether or not the server has an APNs key;
/// revoking the device key also ends the pushes.
/// </summary>
[ApiController]
[Route("api/v1/me/devices/apns")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeApnsDeviceController : ControllerBase
{
    /// <summary>The 400 message for a token, environment or instance address that is not valid.</summary>
    public const string InvalidMessage =
        "The device token must be hex, the environment 'production' or 'sandbox', and the instance an http(s) address.";

    private readonly ICurrentUserService currentUser;
    private readonly ApnsDeviceRegistry registry;

    public MeApnsDeviceController(ICurrentUserService currentUser, ApnsDeviceRegistry registry)
    {
        this.currentUser = currentUser;
        this.registry = registry;
    }

    /// <summary>The 409 message when concurrent registrations kept colliding; the app tries again on its next launch.</summary>
    public const string ConflictMessage = "Another registration of this device or token is in progress; try again.";

    /// <summary>Stores the caller's device token. 204; 400 when it is not valid; 409 when it lost a race twice.</summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Register([FromBody] ApnsDeviceRequest body, CancellationToken ct)
    {
        try
        {
            if (User.GetApiKeyId() is not { } keyId)
            {
                return Unauthorized();
            }

            if (ParseEnvironment(body.Environment) is not { } environment)
            {
                return BadRequest(new ApiErrorResponse(InvalidMessage));
            }

            var user = await currentUser.GetCurrentUserAsync();
            var saved = await registry.RegisterAsync(user.Id, keyId, body.Token, environment, body.InstanceUrl, ct);
            return saved ? NoContent() : BadRequest(new ApiErrorResponse(InvalidMessage));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        {
            return Conflict(new ApiErrorResponse(ConflictMessage));
        }
    }

    /// <summary>Removes the caller's device token; none is a no-op. 204.</summary>
    [HttpDelete]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unregister(CancellationToken ct)
    {
        if (User.GetApiKeyId() is not { } keyId)
        {
            return Unauthorized();
        }

        await registry.UnregisterAsync(keyId, ct);
        return NoContent();
    }

    /// <summary>The gateway named in the request: none means production.</summary>
    internal static ApnsEnvironment? ParseEnvironment(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "production" => ApnsEnvironment.Production,
        "sandbox" or "development" => ApnsEnvironment.Sandbox,
        _ => null,
    };
}
