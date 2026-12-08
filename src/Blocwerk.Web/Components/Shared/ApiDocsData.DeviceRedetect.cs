// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's re-detect routes in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private const string RedetectNotes =
        "Device key only; per-key write limit. The hold editors (owner, admins, moderators); members 403, anyone else 404. The "
        + "service refuses the rest with its message (re-detect turned off for the installation, merges for a non-admin).";

    private static ApiParamDoc RedetectPanelParam => new("panelId", "path", "A live panel photo of the wall.");

    private static ApiParamDoc PlanParam => new("planId", "path", "The planId a re-detect answered.");

    private static ApiEndpointDoc[] DeviceRedetectEndpoints =>
    [
        new("POST", "/api/v1/walls/{wallId}/panels/{panelId}/redetect", "Run the detector on the panel photo and get its proposals.",
            [WallParam, RedetectPanelParam],
            null,
            "{\n  \"planId\": \"<guid>\",\n  \"expiresAt\": \"…\",\n  \"summary\": { \"detected\": 41, \"newHolds\": 3, … },"
                + "\n  \"proposals\": [ { \"key\": \"new:7\", \"kind\": \"NewHold\", \"holdId\": null, \"otherHoldIds\": [], \"detections\": [7],"
                + " \"safe\": true, \"score\": 0.93, \"doubt\": \"None\", \"earlier\": null } ],"
                + "\n  \"detections\": [ { \"index\": 7, \"x\": 0.2, \"y\": 0.2, \"radius\": 0.02, \"shapePoints\": [ … ], \"color\": \"blue\" } ],"
                + "\n  \"photoAspect\": 1.33,\n  \"turnedDown\": 2,\n  \"untraced\": 0\n}",
            RedetectNotes + " The request waits while the detector runs, a minute or two as on the web; a dropped request cancels it. "
                + "A plan with proposals is kept on the server for 30 minutes, for you and this panel only (a newer one replaces "
                + "it; a restart forgets it); without proposals planId is null."),
        new("POST", "/api/v1/walls/{wallId}/panels/{panelId}/redetect/{planId}/apply", "Apply the accepted proposals of a plan.",
            [WallParam, RedetectPanelParam, PlanParam],
            "{\n  \"accepted\": [\"new:7\"]\n}",
            "{\n  \"newHolds\": 1,\n  \"betterShapes\": 0,\n  …,\n  \"stale\": []\n}",
            RedetectNotes + " accepted left out applies what the web applies unasked (shapes, new holds, merges, removals; never "
                + "splits, stacks or hand-made shape offers). The decisions are worked out again against the holds as they are now: "
                + "a proposal whose holds changed since is skipped and named in stale. The plan is used once; 404 { message } for a "
                + "plan that is gone (applied, discarded, expired, another user's or panel's)."),
        new("DELETE", "/api/v1/walls/{wallId}/panels/{panelId}/redetect/{planId}", "Throw a plan away.",
            [WallParam, RedetectPanelParam, PlanParam],
            null,
            null,
            RedetectNotes + " 204, also when it is gone already."),
    ];
}
