// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>Pairing a wall's kiosk tablet and appearing on it, for the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private static ApiEndpointDoc[] DeviceKioskEndpoints =>
    [
        new("POST", "/api/v1/walls/{wallId}/kiosk/pairings", "Register the tablet showing this code as the wall's kiosk.",
            [WallParam],
            "{\n  \"code\": \"123456\"\n}",
            null,
            "Device key only; per-key write limit. Wall admins; members 403, anyone else 404. 204: the wall gets its own "
                + "kiosk key and the tablet sets itself up (the key is never in an answer). An unknown, expired or already used "
                + "code is one 404 { message }; codes are throttled per caller and per code as on the web (429)."),
        new("GET", "/api/v1/walls/{wallId}/kiosk/me", "Whether the wall's kiosk tablet lists you.",
            [WallParam],
            null,
            "{\n  \"appears\": true,\n  \"hasPin\": true\n}",
            "Device key only. Members of the wall, anyone else 404."),
        new("PUT", "/api/v1/walls/{wallId}/kiosk/me", "Appear on the wall's kiosk tablet, or change your PIN there.",
            [WallParam],
            "{\n  \"pin\": \"1234\"\n}",
            null,
            "Device key only; per-key write limit. 204. Anyone at the tablet can pick you and act as you, with a PIN only who knows it. "
                + "pin is 4 to 8 digits; to go without one send withoutPin: true instead. Neither or both is a 400 and changes nothing."),
        new("DELETE", "/api/v1/walls/{wallId}/kiosk/me", "Take yourself off the wall's kiosk tablet; your PIN there is forgotten.",
            [WallParam],
            null,
            null,
            "Device key only; per-key write limit. 204, also when you were not listed."),
    ];
}
