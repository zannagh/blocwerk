// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's 3D runners routes in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private const string RunnerNotes =
        "Device key only; per-key write limit for changes. The service decides who may: wall admins for the card, the "
        + "runner's owner for its walls and revoking (or an installation admin), installation admins for sharing. "
        + "403 { message } otherwise, 404 { message } for an unknown runner.";

    private static ApiParamDoc RunnerParam => new("runnerId", "path", "A 3D runner.");

    private static ApiEndpointDoc[] DeviceRunnerEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/runners", "The wall's 3D runners card: runners that can serve it, and its GPU jobs.",
            [WallParam],
            null,
            "{\n  \"enabled\": true,\n  \"canChangeRunners\": true,\n  \"runners\": [ { \"id\": \"<guid>\", \"name\": \"Gaming PC\", \"isOnline\": true, … } ],"
                + "\n  \"jobs\": [ { \"id\": \"<guid>\", \"status\": \"Queued\", \"progress\": 0, … } ]\n}",
            "Device key only. Wall admins; members 403, anyone else 404. Runners are created on the web only (a runner key "
                + "must not be minted by a device key it would outlive)."),
        new("GET", "/api/v1/walls/{wallId}/progress", "The wall's background jobs: running ones and those that ended in the last hour, with percentage and remaining time.",
            [WallParam],
            null,
            "{\n  \"generatedAt\": \"…\",\n  \"recentHours\": 1,\n  \"jobs\": [ { \"id\": \"holdDetection:<guid>:<guid>\", \"kind\": \"holdDetection\", \"state\": \"running\","
                + " \"step\": 2, \"totalSteps\": 5, \"percent\": 50, \"etaSeconds\": 42.5, \"etaSource\": \"history\", … } ]\n}",
            "Device key only; counted in the key's sync bucket, so poll no more often than every 5 seconds. Wall admins and the owner; "
                + "members 403, anyone else 404, a kiosk 403. "
                + "Same items as GET /api/v1/admin/jobs (kinds holdDetection and holdOutline count the photos uploaded to the wall, "
                + "step of totalSteps; a hold search or a capture's own detection is not among them); "
                + "etaSeconds is null until something measured supports it."),
        new("PUT", "/api/v1/walls/{wallId}/runners/{runnerId}/approval", "Approve another admin's shared runner for this wall, or withdraw it.",
            [WallParam, RunnerParam],
            "{\n  \"value\": true\n}",
            null,
            "Device key only; per-key write limit. Wall admins; 204."),
        new("DELETE", "/api/v1/runners/{runnerId}", "Revoke a runner: its key stops working at once and its job is queued again.",
            [RunnerParam],
            null,
            null,
            RunnerNotes + " 204."),
        new("PUT", "/api/v1/runners/{runnerId}/shared", "Offer the runner to other walls, or stop (installation admins).",
            [RunnerParam],
            "{\n  \"value\": true\n}",
            null,
            RunnerNotes + " 204."),
        new("GET", "/api/v1/runners/{runnerId}/walls", "The walls the runner's owner administers, and which of them it serves.",
            [RunnerParam],
            null,
            "[\n  { \"wallId\": \"<guid>\", \"name\": \"The Attic\", \"serves\": true }\n]",
            RunnerNotes),
        new("PUT", "/api/v1/runners/{runnerId}/walls/{wallId}", "Add or remove one of the owner's walls; answers the walls.",
            [RunnerParam, WallParam],
            "{\n  \"value\": false\n}",
            "[\n  { \"wallId\": \"<guid>\", \"name\": \"The Attic\", \"serves\": false }\n]",
            RunnerNotes),
    ];
}
