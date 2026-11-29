// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.DeviceLinks;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.DeviceLinks;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// <c>POST /api/device-link/password</c>: the companion app signs in with a login username (or confirmed e-mail)
/// and password, plus the six-digit code when the account has two-factor on, and gets a device key exactly as the
/// device link's code exchange gives one.
/// </summary>
/// <remarks>
/// The checks are the web form's own (<see cref="PasswordCredentialCheck"/>): one generic <c>invalid_grant</c> for an
/// unknown login, an account without a password, a wrong password and a locked account, the same lockout, the same
/// code check and replay guard. <c>totp_required</c> and <c>invalid_totp</c> are only ever answered after a right
/// password. Anonymous, JSON only (a cross-site form cannot post), limited per address and per login name, never
/// cached, and off when <see cref="DeviceSignInOptions.PasswordEnabled"/> is false.
/// </remarks>
[ApiController]
[Route("api/device-link/password")]
[AllowAnonymous]
[Produces("application/json")]
public sealed class DevicePasswordSignInController : ControllerBase
{
    /// <summary>The longest login accepted (an e-mail address is at most 320 characters).</summary>
    public const int MaxLoginLength = 320;

    /// <summary>The longest password accepted, so nobody makes the server hash megabytes.</summary>
    public const int MaxPasswordLength = 1024;

    private readonly PasswordCredentialCheck credentials;
    private readonly IApiKeyService apiKeys;
    private readonly DevicePasswordSignInLimits limits;
    private readonly DeviceSignInOptions options;
    private readonly ILogger<DevicePasswordSignInController> logger;

    public DevicePasswordSignInController(
        PasswordCredentialCheck credentials,
        IApiKeyService apiKeys,
        DevicePasswordSignInLimits limits,
        DeviceSignInOptions options,
        ILogger<DevicePasswordSignInController> logger)
    {
        this.credentials = credentials;
        this.apiKeys = apiKeys;
        this.limits = limits;
        this.options = options;
        this.logger = logger;
    }

    /// <summary>Checks the credentials and answers with a new device key, or why not.</summary>
    [HttpPost]
    [EnableRateLimiting(DevicePasswordSignInRateLimit.Policy)]
    public async Task<IActionResult> SignIn([FromBody] DevicePasswordSignInRequest body, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!options.PasswordEnabled)
        {
            return NotFound();
        }

        var deviceName = DeviceLinkRequest.CleanDeviceName(body.Device);
        if (deviceName is null || string.IsNullOrWhiteSpace(body.Login) || string.IsNullOrEmpty(body.Password)
            || body.Login.Length > MaxLoginLength || body.Password.Length > MaxPasswordLength)
        {
            return BadRequest(new DeviceLinkTokenError("invalid_request"));
        }

        if (!limits.TryAttempt(body.Login, out var retryAfter))
        {
            Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests);
        }

        var user = await ProveAsync(body);
        if (user.Error is { } error)
        {
            return BadRequest(new DeviceLinkTokenError(error));
        }

        return await MintAsync(user.User!, deviceName, ct);
    }

    /// <summary>The password, then the code when the account has two-factor on: the proven account, or the error code.</summary>
    private async Task<(User? User, string? Error)> ProveAsync(DevicePasswordSignInRequest body)
    {
        var check = await credentials.CheckPasswordAsync(body.Login, body.Password, allowEmail: true);
        if (check.User is not { } user)
        {
            logger.LogInformation("Device password sign-in refused: unknown login, wrong password or locked account");
            return (null, "invalid_grant");
        }

        if (check.Outcome == PasswordCheckOutcome.Passed)
        {
            return (user, null);
        }

        if (string.IsNullOrWhiteSpace(body.TotpCode))
        {
            return (null, "totp_required");
        }

        var (outcome, proven) = await credentials.CheckTotpAsync(user.Id, body.TotpCode.Trim());
        if (outcome == TotpCheckOutcome.Passed && proven is not null)
        {
            return (proven, null);
        }

        logger.LogInformation("Device password sign-in refused for user {UserId}: second factor {Outcome}", user.Id, outcome);
        return (null, outcome == TotpCheckOutcome.Refused ? "invalid_grant" : "invalid_totp");
    }

    private async Task<IActionResult> MintAsync(User user, string deviceName, CancellationToken ct)
    {
        try
        {
            var (key, token) = await apiKeys.CreateDeviceKeyAsync(user.Id, DeviceLinkService.KeyNamePrefix + deviceName, ct);
            logger.LogInformation("Device password sign-in: key {ApiKeyId} made for user {UserId}", key.Id, user.Id);
            return Ok(new DeviceLinkTokenResponse(token, key.Id, key.Name));
        }
        catch (Exception ex) when (ex is ApiKeySessionRestrictedException or KioskRestrictedException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(ex.Message));
        }
    }
}
