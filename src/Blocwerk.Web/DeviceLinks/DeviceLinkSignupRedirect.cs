// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Http;

namespace Blocwerk.Web.DeviceLinks;

/// <summary>
/// "Create an account" in the companion app opens <c>/device-link</c> with <c>signup=1</c>. A signed-out visitor is then
/// sent to <c>/signup</c> (which returns to the device link once the account is made) instead of to the sign-in form.
/// Without the hint, or on any other page, nothing changes, so an older app lands on the sign-in form as before.
/// </summary>
public static class DeviceLinkSignupRedirect
{
    /// <summary>The query name of the hint.</summary>
    public const string Hint = "signup";

    /// <summary>
    /// The sign-up address for a challenge on <paramref name="request"/>, or null when the request is not the device
    /// link's page with the hint.
    /// </summary>
    public static string? SignupLocation(HttpRequest request)
    {
        if (!request.Path.Equals("/device-link", StringComparison.OrdinalIgnoreCase) || request.Query[Hint] != "1")
        {
            return null;
        }

        var back = request.PathBase + request.Path + request.QueryString;
        return $"{request.PathBase}/signup?returnUrl={Uri.EscapeDataString(back)}";
    }
}
