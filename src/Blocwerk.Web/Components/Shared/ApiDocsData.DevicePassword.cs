// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's username and password sign-in in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private const string DevicePasswordNote =
        "No key: anonymous, 5 a minute per address and 10 per 15 minutes per account (its username and e-mail "
        + "share one budget). A kiosk tablet gets 403 before the credentials are checked. Answers like POST "
        + "/api/device-link/token: the same key name, an older key of the same name revoked, at most 5 live device "
        + "keys, fresh enough to link an Apple ID right after. The web sign-in's checks and lockout (5 wrong tries "
        + "lock the account for 15 minutes). 400 { error: \"invalid_grant\" } for an unknown login, a wrong password, "
        + "an account without a password or a locked one, all alike; 400 { error: \"totp_required\" } after a right "
        + "password when the account has two-factor on: send the same body again with totpCode; 400 { error: "
        + "\"invalid_totp\" } for a wrong or used code. totpCode also takes a recovery code, but not the last one: 400 "
        + "{ error: \"last_recovery_code\", message } sends the person to the browser and leaves the code. 400 "
        + "{ error: \"invalid_request\" } for a missing field or "
        + "device name; 429 with Retry-After; 404 for any body when the instance turned it off (DeviceSignIn:PasswordEnabled).";

    private static ApiEndpointDoc[] DevicePasswordEndpoints =>
    [
        new("POST", "/api/device-link/password", "Sign the device in with a username (or e-mail) and password.",
            [],
            "{\n  \"login\": \"anna\",\n  \"password\": \"…\",\n  \"totpCode\": null,\n  \"device\": \"Anna's iPhone\"\n}",
            "{\n  \"token\": \"bwk_…\",\n  \"keyId\": \"<guid>\",\n  \"name\": \"iPhone: Anna's iPhone\"\n}",
            DevicePasswordNote),
    ];
}
