// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's routes for where a wall's photo and 3D scan stand, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string WallStandingAnswer =
        "{\n  \"photo\": { \"text\": \"Finding and outlining holds on this photo…\", \"busy\": true, \"alert\": false, \"canRetry\": false },\n"
            + "  \"scan\": { \"scanId\": \"<guid>\", \"step\": \"Received\", \"text\": \"A new 3D scan of this wall is uploaded and waits to be processed.\",\n"
            + "    \"busy\": false, \"alert\": false, \"canStart\": true, \"start\": \"Start processing\", \"scanAgain\": false,\n"
            + "    \"checkModel\": false, \"openUpdate\": false, \"reviewWaits\": false }\n}";

    private const string WallStandingNotes =
        "Device key only; members of the wall, 404 for anyone else. photo and scan are null when the page shows no line, and both "
            + "for a guest. text is the page's sentence: show it as it is. canRetry, canStart, scanAgain, checkModel, openUpdate and reviewWaits "
            + "are for the wall's admins and false on a kiosk. Start a scan with POST /api/walls/{wallId}/scans/{scanId}/process.";

    private static ApiEndpointDoc[] DeviceWallStandingEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/standing", "What the wall page says about the first photo's hold search and the newest 3D scan.",
            [WallParam],
            null,
            WallStandingAnswer,
            WallStandingNotes),
        new("POST", "/api/v1/walls/{wallId}/standing/retry-photo", "Search the first photo's holds again.",
            [WallParam],
            null,
            null,
            WallAdminNotes + " Not from a kiosk. 204; 409 { message } when no hold search is waiting."),
    ];
}
