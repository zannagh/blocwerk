// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's kiosk tablet pairing route in the device-key reference.</summary>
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
    ];
}
