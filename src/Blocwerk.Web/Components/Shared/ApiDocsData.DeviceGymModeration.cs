// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>A gym's reports and the people barred from it, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string GymReportNotes = "Device key only. The gym's admins and moderators, else 403. ";

    private const string GymBarNotes = "Device key only. The gym's admins alone, else 403. ";

    private static ApiParamDoc[] GymReportParams => [GymParam, new("reportId", "path", "A report of the gym.")];

    private static ApiParamDoc[] GymBarParams => [GymParam, new("barId", "path", "A bar of the gym.")];

    private static ApiEndpointDoc[] DeviceGymModerationEndpoints =>
    [
        new("GET", "/api/v1/gyms/{gymId}/reports", "What was reported in the gym's sections, newest first.",
            [GymParam, new("status", "query", "open (default) or all.")],
            null,
            "[\n  { \"id\": \"<guid>\", \"sectionName\": \"Cave\", \"kind\": \"Comment\", \"targetId\": \"<guid>\", \"reason\": \"Offensive\", \"note\": null,\n"
            + "    \"text\": \"Rude words\", \"status\": \"Open\", \"createdAt\": \"2026-12-20T18:05:00+00:00\", \"handledAt\": null }\n]",
            GymReportNotes + "At most 200. It does not say who reported or whose it is. Reports about one of the gym's people go to the app admins alone."),
        new("POST", "/api/v1/gyms/{gymId}/reports/{reportId}/dismiss", "Keep what was reported and close the report.", GymReportParams, null, null,
            GymReportNotes + "204. 404 for a report that is not in the gym's list."),
        new("POST", "/api/v1/gyms/{gymId}/reports/{reportId}/remove", "Delete the reported comment or clip, or take the boulder down.", GymReportParams, null, null,
            GymReportNotes + "204, also when it was gone already. Closes every open report on it."),
        new("POST", "/api/v1/gyms/{gymId}/reports/{reportId}/bar", "Bar whoever the report is about.", GymReportParams, null, null,
            GymBarNotes + "204, also when they are barred already. Works on a closed report too."),
        new("GET", "/api/v1/gyms/{gymId}/bars", "Who is barred from the gym's sections, the latest first.", [GymParam], null,
            "[\n  { \"id\": \"<guid>\", \"name\": null, \"fromKind\": \"Comment\", \"since\": \"2026-12-20T18:05:00+00:00\" }\n]",
            GymBarNotes + "name is null for somebody who does not show it in gyms."),
        new("POST", "/api/v1/gyms/{gymId}/bars", "Bar whoever left something in the gym's sections.", [GymParam],
            "{\n  \"kind\": \"Comment\",\n  \"targetId\": \"<guid>\"\n}", null,
            GymBarNotes + "kind is Comment, BetaVideo, Boulder or DisputeMessage. 204, also when they are barred already. 400 with the reason when it is gone or they can't be barred."),
        new("DELETE", "/api/v1/gyms/{gymId}/bars/{barId}", "Lift a bar.", GymBarParams, null, null,
            GymBarNotes + "204, also when it is lifted already. What was taken down stays away."),
        new("POST", "/api/v1/gyms/{gymId}/bars/{barId}/take-down",
            "Delete all the comments, clips, ratings and grade votes of somebody barred there, and take down the boulders they added.", GymBarParams, null,
            "{\n  \"takenDown\": 4\n}",
            GymBarNotes + "Deleted things can't be brought back; their own logs stay. 400 once the bar is lifted or they help run the gym."),
    ];
}
