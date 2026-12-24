// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's re-detect routes in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private const string RedetectNotes =
        "Device key only; per-key write limit unless noted. The hold editors (owner, admins, moderators); members 403, anyone else 404. The "
        + "service refuses the rest with its message (re-detect turned off for the installation, merges for a non-admin).";

    private static ApiParamDoc RedetectPanelParam => new("panelId", "path", "A live panel photo of the wall.");

    private static ApiParamDoc PlanParam => new("planId", "path", "The planId a re-detect answered.");

    private static ApiEndpointDoc[] DeviceRedetectEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/panels/{panelId}/redetect", "Whether re-detect is switched on for this installation.",
            [WallParam, RedetectPanelParam],
            null,
            "{\n  \"available\": true\n}",
            RedetectNotes + " Sync rate limit. Ask before offering re-detect: where it is false, starting one only answers a Failed "
                + "plan. 404 { message } for a panel that is not the wall's."),
        new("POST", "/api/v1/walls/{wallId}/panels/{panelId}/redetect", "Start re-detecting the panel photo; poll the plan it answers.",
            [WallParam, RedetectPanelParam],
            null,
            "{\n  \"planId\": \"<guid>\",\n  \"state\": \"Running\",\n  \"expiresAt\": \"…\",\n  \"plan\": null,\n  \"message\": null\n}",
            RedetectNotes + " 202 at once, with a Location to poll; the detector runs in the background (a minute or two). A plan "
                + "you started for this panel before is cancelled and this one takes its place. The server runs two re-detects at a "
                + "time and queues four more, and one user has one running and one waiting; beyond either 429 with Retry-After. "
                + "404 { message } for a panel that is not the wall's."),
        new("GET", "/api/v1/walls/{wallId}/panels/{panelId}/redetect/{planId}", "The plan's state: Running, Ready with its proposals, or Failed.",
            [WallParam, RedetectPanelParam, PlanParam],
            null,
            "{\n  \"planId\": \"<guid>\",\n  \"state\": \"Ready\",\n  \"expiresAt\": \"…\",\n  \"plan\": {\n    \"summary\": { \"detected\": 41, \"newHolds\": 3, … },"
                + "\n    \"proposals\": [ { \"key\": \"new:7\", \"kind\": \"NewHold\", \"holdId\": null, \"otherHoldIds\": [], \"detections\": [7],"
                + " \"safe\": true, \"score\": 0.93, \"doubt\": \"None\", \"earlier\": null } ],"
                + "\n    \"detections\": [ { \"index\": 7, \"x\": 0.2, \"y\": 0.2, \"radius\": 0.02, \"shapePoints\": [ … ], \"color\": \"blue\" } ],"
                + "\n    \"photoAspect\": 1.33,\n    \"turnedDown\": 2,\n    \"untraced\": 0\n  },\n  \"message\": null\n}",
            RedetectNotes + " Sync rate limit. A Failed plan says why in message (re-detect turned off, a refusal, or cancelled). "
                + "A plan is kept 30 minutes from when it is ready, for you and this panel only; a restart forgets it. 404 { message } "
                + "for a plan that is gone."),
        new("POST", "/api/v1/walls/{wallId}/panels/{panelId}/redetect/{planId}/apply", "Apply the accepted proposals of a ready plan.",
            [WallParam, RedetectPanelParam, PlanParam],
            "{\n  \"accepted\": [\"new:7\"]\n}",
            "{\n  \"newHolds\": 1,\n  \"betterShapes\": 0,\n  …,\n  \"stale\": []\n}",
            RedetectNotes + " accepted is required (400 without it; an empty list applies nothing). The decisions are worked out "
                + "again against the holds as they are now: a proposal whose holds changed since is skipped and named in stale. 409 "
                + "while the plan is not ready, another update holds the wall's holds, or the panel's photo was removed or replaced "
                + "since; the plan is used once; 404 { message } for "
                + "a plan or a panel that is gone."),
        new("DELETE", "/api/v1/walls/{wallId}/panels/{panelId}/redetect/{planId}", "Cancel a running plan, or throw a plan away.",
            [WallParam, RedetectPanelParam, PlanParam],
            null,
            null,
            RedetectNotes + " 204, also when it is gone already. A detection under way finishes on the server, then is dropped."),
    ];
}
