// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's wall settings, photo and role routes, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string WallAdminNotes =
        "Device key only; admins of the wall (the owner included). 404 for a wall you are not a member of, 403 { message } "
        + "for a member without the role.";

    private const string WallSettingsAnswer =
        "{\n  \"name\": \"The Attic\",\n  \"description\": null,\n  \"angle\": 40,\n  \"underMaintenance\": false,\n  \"myRole\": \"Admin\","
        + "\n  \"ownerId\": \"<guid>\",\n  \"photoSha\": \"<hex>\",\n  \"panelCount\": 1,\n  \"allowAnonymousKiosk\": false,"
        + "\n  \"allowKioskKeyboardShortcuts\": false,\n  \"showScanViewOnKiosk\": false,\n  \"underMaintenanceByMe\": false,\n  \"deploymentRunnerOptOut\": false,\n  \"inBetweenGrades\": false\n}";

    private static ApiEndpointDoc[] DeviceWallAdminEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/settings", "The wall's settings and your role on it.",
            [WallParam],
            null,
            WallSettingsAnswer,
            "Device key only; members of the wall. myRole is Member, Moderator or Admin (the owner is Admin)."),
        new("PATCH", "/api/v1/walls/{wallId}/settings", "Change any of the settings; a field you leave out stays as it is.",
            [WallParam],
            "{\n  \"name\": \"The Attic\",\n  \"description\": \"\",\n  \"angle\": 40,\n  \"underMaintenance\": true\n}",
            WallSettingsAnswer,
            WallAdminNotes + " description \"\" clears it; angle 0 to 90; an unknown field is a 400."),
        new("PUT", "/api/v1/walls/{wallId}/in-between-grades", "Allow grades between two neighbours (6B+/6C) on the wall, or stop them.",
            [WallParam],
            "{\n  \"allowed\": true\n}",
            WallSettingsAnswer,
            "Device key only; admins and moderators of the wall, unlike the other settings. 404 for a wall you are not a member of, "
            + "403 { message } for a member without the role. Boulders keep the grades they have when it is switched off."),
        new("GET", "/api/v1/walls/{wallId}/public", "Whether the wall is public, and whether you may change that.",
            [WallParam],
            null,
            "{\n  \"available\": true,\n  \"isPublic\": false,\n  \"switchedOn\": true,\n  \"leaderboardShown\": false\n}",
            "Device key only; members of the wall. available is true for the wall's owner only (not other admins, never the demo wall). "
            + "404 while the server has public walls switched off, except for the owner of a wall still marked public (switchedOn false: it can only be made private)."),
        new("PUT", "/api/v1/walls/{wallId}/public/leaderboard", "Show the public wall's leaderboard to visitors, or hide it from them.",
            [WallParam],
            "{\n  \"shown\": true\n}",
            "{\n  \"available\": true,\n  \"isPublic\": true,\n  \"switchedOn\": true,\n  \"leaderboardShown\": true\n}",
            "Device key only; the wall's owner only. Off until the owner switches it on, and off again once the wall is private. "
            + "shown true is a 400 for a wall that is not public, and a 404 while the server has public walls switched off; shown false works in both cases."),
        new("PUT", "/api/v1/walls/{wallId}/public", "Make the wall public (anyone reads it without an account) or private again.",
            [WallParam],
            "{\n  \"isPublic\": true,\n  \"visitorsSeeTheWall\": true,\n  \"photosLookedOver\": true,\n  \"settersAgreed\": true\n}",
            "{\n  \"available\": true,\n  \"isPublic\": true,\n  \"switchedOn\": true,\n  \"leaderboardShown\": false\n}",
            "Device key only; the wall's owner only (403 for anybody else, admins included). Going public needs all three checklist "
            + "fields true (400 otherwise); going private needs only isPublic false and takes effect at once. "
            + "404 while the server has public walls switched off."),
        new("PUT", "/api/v1/walls/{wallId}/photo", "Upload the first photo of a wall that has no photo and no panels yet.",
            [WallParam, ClientRequestIdParam],
            "// the raw photo as the body: image/jpeg, image/png or image/heic",
            "{\n  \"photoSha\": \"<hex>\"\n}",
            WallAdminNotes + " clientRequestId is required; the same one again returns the stored photo. At most 20 MB, the bytes "
                + "must be the declared type (415), metadata is removed; 409 when the wall already has a photo or panels."),
        new("PUT", "/api/v1/walls/{wallId}/members/{userId}/role", "Set a member's role.",
            [WallParam, new("userId", "path", "A member of the wall.")],
            "{\n  \"role\": \"Moderator\"\n}",
            "{\n  \"userId\": \"<guid>\",\n  \"role\": \"Moderator\"\n}",
            WallAdminNotes + " role is Member, Moderator, Admin or Guest (read-only: every write to the wall is then refused "
                + "with 403). The owner's role can't be changed, and you can't take your own admin role away (403)."),
        new("GET", "/api/v1/walls/{wallId}/scan-mode", "Recent 3D scans of the wall and whether you may remove them. Every wall takes scans: mode is always Scan, canSwitchToPanels always true (kept for the released app).",
            [WallParam],
            null,
            "{\n  \"mode\": \"Scan\",\n  \"canSwitchToPanels\": true,\n  \"scans\": [ { \"scanId\": \"<guid>\", \"createdAt\": \"…\", \"totalBytes\": 1048576,"
                + "\n    \"placement\": { \"method\": \"holds\", \"accuracyMm\": 11.5, \"grade\": \"good\", \"warnings\": [\"size-unpinned\"],"
                + " \"tips\": [\"film-wall-ends\"], \"sizeVsModel\": { \"scale\": 0.99516, \"widthMm\": [4980, 5004], \"heightMm\": [3500, 3517] } } } ],"
                + "\n  \"mayDeleteScans\": false\n}",
            WallAdminNotes + " A scan's placement is null until a result was imported, and stays null for results of older runners. "
                + "grade is good, fair, poor or reference (the scan made the wall's first model); warnings and tips are open lists of "
                + "short codes, so keep unknown ones. sizeVsModel ([stored, scan] in mm) is information only and may be null."),
        new("PUT", "/api/v1/walls/{wallId}/scan-mode", "Kept for the released app: accepts Scan or Panels, changes nothing and answers as GET. Every wall takes scans.",
            [WallParam],
            "{\n  \"mode\": \"Scan\"\n}",
            null,
            WallAdminNotes),
        new("DELETE", "/api/v1/walls/{wallId}/scans/{scanId}", "Remove a received scan with its files.",
            [WallParam, new("scanId", "path", "A received scan of the wall.")],
            null,
            null,
            "Device key only; administrators of the installation. 409 for an upload still open."),
        new("GET", "/api/v1/walls/{wallId}/scans/{scanId}/process", "What the web's \"Process this scan\" panel shows: the photos with their panels and why processing cannot start now.",
            [WallParam, new("scanId", "path", "A received scan of the wall.")],
            null,
            "{\n  \"scanId\": \"<guid>\",\n  \"photos\": [ { \"file\": \"photos/p01.heic\", \"col\": 1, \"row\": -2 } ],"
                + "\n  \"hasActiveModel\": true,\n  \"openUpdate\": false,\n  \"blocked\": null,\n  \"jobId\": null\n}",
            "Device key only; the wall's owner and admins and administrators of the installation. 404 for a wall you are not a "
                + "member of (unless you administer the installation), 403 { message } for a member without the role, 404 { message } for an unknown scan. "
                + "Start with POST /api/walls/{wallId}/scans/{scanId}/process."),
        new("DELETE", "/api/v1/walls/{wallId}", "Delete the wall for good, with its boulders, ascents, photos and beta videos.",
            [WallParam],
            "{\n  \"confirmName\": \"The Attic\"\n}",
            null,
            "Device key only; the wall's owner only (403 for other admins). confirmName must equal the wall's name exactly (400)."),
        new("POST", "/api/v1/walls", "Create a wall you own (the web's + New Wall); upload its photo with PUT …/photo next.",
            [],
            "{\n  \"clientRequestId\": \"<guid>\",\n  \"name\": \"The Attic\",\n  \"description\": null,\n  \"angle\": 40\n}",
            "{\n  \"wallId\": \"<guid>\",\n  \"name\": \"The Attic\",\n  \"description\": null,\n  \"angle\": 40\n}",
            "Device key only. clientRequestId is required; the same one again returns the same wall. Name 1-256, angle 0-90."),
        new("GET", "/api/v1/walls/allowance", "How many walls of your own you have and may have, and your newest request for one more.",
            [],
            null,
            "{\n  \"homeWalls\": 2,\n  \"allowed\": 2,\n  \"mayAdd\": false,\n  \"request\": null\n}",
            "Device key only. allowed is null for no limit. A gym's walls do not count."),
        new("POST", "/api/v1/walls/requests", "Ask for one more wall of your own; an app admin decides.",
            [],
            "{\n  \"reason\": \"A second board in the cellar.\"\n}",
            "{\n  \"id\": \"<guid>\",\n  \"reason\": \"A second board in the cellar.\",\n  \"status\": \"Pending\",\n  \"createdAt\": \"<time>\",\n  \"answer\": null\n}",
            "Device key only. Only at the limit, one open request at a time, at most 3 a day (400 with the reason)."),
        new("POST", "/api/v1/gyms/{gymId}/walls", "Create a wall in a gym you help run; upload its photo with PUT …/photo next.",
            [GymParam],
            "{\n  \"clientRequestId\": \"<guid>\",\n  \"name\": \"Spray wall\",\n  \"description\": null,\n  \"angle\": 40,\n"
                + "  \"visitorsSeeTheWall\": true,\n  \"photosLookedOver\": true,\n  \"settersAgreed\": true\n}",
            "{\n  \"wallId\": \"<guid>\",\n  \"name\": \"Spray wall\",\n  \"description\": null,\n  \"angle\": 40\n}",
            "Device key only. As POST /api/v1/walls. A gym's wall is public, so all three points must be true (400 else). 403 when you don't help run the gym."),
        new("GET", "/api/v1/walls/{wallId}/gym", "The gym you may take the wall out of; 204 when there is none, or not for you.",
            [WallParam],
            null,
            "{\n  \"gymId\": \"<guid>\",\n  \"gymName\": \"Blockhaus\",\n  \"isOwner\": true\n}",
            "Device key only. For the wall's owner and the gym's admins."),
        new("DELETE", "/api/v1/walls/{wallId}/gym", "Take the wall out of its gym: a private home wall again, for good.",
            [WallParam],
            null,
            null,
            "Device key only. The wall's owner and the gym's admins, else 403. 204, also for a wall in no gym. An existing wall can't be put into a gym. 409 when its owner asks and has no room for one more wall of their own."),
    ];
}
