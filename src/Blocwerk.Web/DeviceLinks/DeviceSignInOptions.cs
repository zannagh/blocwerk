// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.DeviceLinks;

/// <summary>
/// Instance settings of the companion app's sign-in, bound from the <c>DeviceSignIn</c> section
/// (env <c>DEVICESIGNIN__PASSWORDENABLED</c>).
/// </summary>
public sealed class DeviceSignInOptions
{
    /// <summary>The configuration section name.</summary>
    public const string Section = "DeviceSignIn";

    /// <summary>
    /// Whether the app may sign in with a username and password (<c>POST /api/device-link/password</c>).
    /// Default on; off, the route answers 404 and the app keeps the browser link and Sign in with Apple.
    /// </summary>
    public bool PasswordEnabled { get; set; } = true;
}
