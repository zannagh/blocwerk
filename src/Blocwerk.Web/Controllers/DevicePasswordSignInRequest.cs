// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/device-link/password</c>.</summary>
/// <param name="Login">The login username, or the account's confirmed e-mail address.</param>
/// <param name="Password">The password.</param>
/// <param name="TotpCode">The six-digit code or a recovery code, once the server answered <c>totp_required</c>.</param>
/// <param name="Device">The device name the key is called after (<c>iPhone: &lt;device&gt;</c>).</param>
public sealed record DevicePasswordSignInRequest(
    [property: JsonPropertyName("login")] string? Login,
    [property: JsonPropertyName("password")] string? Password,
    [property: JsonPropertyName("totpCode")] string? TotpCode,
    [property: JsonPropertyName("device")] string? Device);
