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

    private const string RecognitionAnswer =
        "{\n  \"attempt\": \"<guid>\",\n  \"version\": 7,\n  \"stage\": \"Outlining\",\n  \"holdCount\": 412,\n  \"volumeCount\": 6,\n  \"tracedCount\": 131,\n  \"directionCount\": 0,\n  \"directedCount\": 0,\n  \"directionsPending\": false,"
            + "\n  \"holds\": [ { \"id\": 12, \"x\": 0.31, \"y\": 0.44, \"width\": 0.03, \"height\": 0.02, \"volume\": false, \"traced\": true, "
            + "\"shape\": [ { \"dx\": -0.015, \"dy\": 0.004 }, … ], \"shapeHoles\": null, \"color\": \"red\" } ]\n}";

    private const string RecognitionNotes =
        " Ask about once a second with ?attempt={attempt}&since={version} of the last answer: holds then has only what changed, each complete. "
            + "Another attempt means: forget every hold. stage is Detecting, Outlining, Saving, Directing, Done or Failed; treat any other word as still working. "
            + "Directing: the holds are stored and pull directions are suggested, directedCount of directionCount, each as a hold's proposedPull "
            + "{ dx, dy, certainty }; only who may edit the wall's holds hears of them. "
            + "directionsPending: the server still works on the missing ones; true at Done means that more may come onto the stored holds. "
            + "204 when nothing is running, also after a restart of the server.";

    private static ApiEndpointDoc[] DeviceWallStandingEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/standing", "What the wall page says about the first photo's hold search and the newest 3D scan.",
            [WallParam],
            null,
            WallStandingAnswer,
            WallStandingNotes),
        new("GET", "/api/v1/walls/{wallId}/standing/recognition", "What the first photo's hold search has found so far, to draw while it runs.",
            [WallParam],
            null,
            RecognitionAnswer,
            "Device key only; members of the wall, 404 for anyone else, 204 for a guest." + RecognitionNotes),
        new("POST", "/api/v1/walls/{wallId}/standing/retry-photo", "Search the first photo's holds again.",
            [WallParam],
            null,
            null,
            WallAdminNotes + " Not from a kiosk. 204; 409 { message } when no hold search is waiting."),
    ];
}
