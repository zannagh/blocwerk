// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's routes for emptying a wall its first scan made, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private static ApiEndpointDoc[] DeviceStartAgainEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/start-again", "Whether the wall can be emptied and started again, and what would go.",
            [WallParam],
            null,
            "{\n  \"offer\": { \"scanId\": \"<guid>\", \"panels\": 2, \"holds\": 22, \"angle\": 40, \"stopped\": null }\n}",
            WallAdminNotes + " offer is null when it is not offered: only while the first scan is all the wall has and nobody has set a boulder. "
                + "stopped is a sentence why it is not possible now. angle is the wall's angle from before the scan, null when it stays as it is."),
        new("POST", "/api/v1/walls/{wallId}/start-again", "Empty the wall: what its first scan brought goes for good.",
            [WallParam],
            "{\n  \"scanId\": \"<guid>\"\n}",
            null,
            WallAdminNotes + " scanId is the offer's. The 3D model, the photos and the holds go; the scan stays and can be used again. "
                + "409 { message } with the reason when it is not possible (any more). After a lost answer read the offer again, never repeat the write by itself."),
    ];
}
