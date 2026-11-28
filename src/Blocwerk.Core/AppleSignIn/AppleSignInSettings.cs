// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.AppleSignIn;

/// <summary>The <c>AppleSignIn</c> configuration section: what a native Sign in with Apple token must be issued for.</summary>
public sealed class AppleSignInSettings
{
    /// <summary>The configuration section's name.</summary>
    public const string SectionName = "AppleSignIn";

    /// <summary>The iOS app's bundle id, the audience of the tokens it receives from Apple.</summary>
    public const string IosBundleId = "me.zannagh.blocwerk.ios";

    /// <summary>The web Sign in with Apple's Services ID, the audience of tokens from the web flow.</summary>
    public const string WebServicesId = "me.zannagh.blocwerk.web";

    /// <summary>The environment variable holding the Services ID the web flow signs in with.</summary>
    public const string ServicesIdVariable = "APPLE_SIGNIN_SERVICES_ID";

    /// <summary>
    /// Gets or sets the audiences (<c>aud</c>) the native routes accept: the iOS app's bundle id by default. Configured as
    /// <c>AppleSignIn__AllowedAudiences__0</c>, <c>__1</c>, …; a configured list replaces the default.
    /// </summary>
    public string[] AllowedAudiences { get; set; } = [IosBundleId];

    /// <summary>
    /// Gets or sets the audiences the web Sign in with Apple flow accepts. By default the Services ID the web flow
    /// signs in with (<see cref="ServicesIdVariable"/>), so changing that never leaves its tokens refused; without it,
    /// <see cref="WebServicesId"/>. A configured list (<c>AppleSignIn__WebAudiences__0</c>, …) replaces the default.
    /// The native routes never accept these.
    /// </summary>
    public string[] WebAudiences { get; set; } = [WebServicesId];

    /// <summary>Gets or sets where Apple publishes its signing keys.</summary>
    public string KeysUrl { get; set; } = "https://appleid.apple.com/auth/keys";
}
