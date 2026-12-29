// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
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
/// password, <c>last_recovery_code</c> only next to a right one. A kiosk tablet is refused before the credentials are looked at, so it never touches the lockout or spends
/// a code. Anonymous, JSON only (a cross-site form cannot post), limited per address and per account, never cached,
/// and off (<see cref="DevicePasswordSignInSwitchAttribute"/>) when <see cref="DeviceSignInOptions.PasswordEnabled"/>
/// is false.
/// </remarks>
[ApiController]
[OpenApiAppRoute]
[Route("api/device-link/password")]
[AllowAnonymous]
[Produces("application/json")]
[DevicePasswordSignInSwitch]
public sealed class DevicePasswordSignInController : ControllerBase
{
    /// <summary>The longest login accepted (an e-mail address is at most 320 characters).</summary>
    public const int MaxLoginLength = 320;

    /// <summary>The longest password accepted, so nobody makes the server hash megabytes.</summary>
    public const int MaxPasswordLength = 1024;

    /// <summary>The longest code accepted: a recovery code with any spaces and dashes somebody types.</summary>
    public const int MaxCodeLength = 64;

    /// <summary>What the person reads whose last recovery code is right: this route can't switch two-factor off.</summary>
    public const string LastRecoveryCodeMessage =
        "This is your last recovery code. Sign in with the browser to use it: there you can switch two-factor off as well, so you don't lock yourself out.";

    /// <summary>The 403 message on a kiosk tablet, the Apple sign-in's own.</summary>
    public const string KioskRefusal = "A kiosk tablet cannot sign in a device.";

    private readonly PasswordCredentialCheck credentials;
    private readonly IApiKeyService apiKeys;
    private readonly DevicePasswordSignInLimits limits;
    private readonly IKioskContext kiosk;
    private readonly ILogger<DevicePasswordSignInController> logger;

    public DevicePasswordSignInController(
        PasswordCredentialCheck credentials,
        IApiKeyService apiKeys,
        DevicePasswordSignInLimits limits,
        IKioskContext kiosk,
        ILogger<DevicePasswordSignInController> logger)
    {
        this.credentials = credentials;
        this.apiKeys = apiKeys;
        this.limits = limits;
        this.kiosk = kiosk;
        this.logger = logger;
    }

    /// <summary>Checks the credentials and answers with a new device key, or why not.</summary>
    [HttpPost]
    [ProducesResponseType<DeviceLinkTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DeviceLinkTokenError>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [EnableRateLimiting(DevicePasswordSignInRateLimit.Policy)]
    public async Task<IActionResult> SignIn([FromBody] DevicePasswordSignInRequest body, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var deviceName = DeviceLinkRequest.CleanDeviceName(body.Device);
        if (deviceName is null || string.IsNullOrWhiteSpace(body.Login) || string.IsNullOrEmpty(body.Password)
            || body.Login.Length > MaxLoginLength || body.Password.Length > MaxPasswordLength
            || body.TotpCode?.Length > MaxCodeLength)
        {
            return BadRequest(new DeviceLinkTokenError("invalid_request"));
        }

        await kiosk.InitializeAsync();
        if (kiosk.IsKiosk)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(KioskRefusal));
        }

        var account = await credentials.FindAccountAsync(body.Login);
        if (!limits.TryAttempt(account?.Id, body.Login, out var retryAfter))
        {
            Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests);
        }

        var proven = await ProveAsync(account, body);
        if (proven.Error is { } error)
        {
            return BadRequest(error);
        }

        return await MintAsync(proven.User!, deviceName, ct);
    }

    /// <summary>The password, then the code when the account has two-factor on: the proven account, or the error code.</summary>
    private async Task<(User? User, DeviceLinkTokenError? Error)> ProveAsync(User? account, DevicePasswordSignInRequest body)
    {
        var check = await credentials.CheckPasswordAsync(account, body.Password!);
        if (check.User is not { } user)
        {
            logger.LogInformation("Device password sign-in refused: unknown login, wrong password or locked account");
            return (null, new DeviceLinkTokenError("invalid_grant"));
        }

        if (check.Outcome == PasswordCheckOutcome.Passed)
        {
            return (user, null);
        }

        if (string.IsNullOrWhiteSpace(body.TotpCode))
        {
            return (null, new DeviceLinkTokenError("totp_required"));
        }

        var (outcome, proven) = await credentials.CheckTotpAsync(user.Id, body.TotpCode.Trim(), user.SessionsEndedAt);
        if (outcome == TotpCheckOutcome.Passed && proven is not null)
        {
            return (proven, null);
        }

        logger.LogInformation("Device password sign-in refused for user {UserId}: second factor {Outcome}", user.Id, outcome);
        return (null, outcome switch
        {
            TotpCheckOutcome.Refused => new DeviceLinkTokenError("invalid_grant"),
            TotpCheckOutcome.LastRecoveryCode => new DeviceLinkTokenError("last_recovery_code", LastRecoveryCodeMessage),
            _ => new DeviceLinkTokenError("invalid_totp"),
        });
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
