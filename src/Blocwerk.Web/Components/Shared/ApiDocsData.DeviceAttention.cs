// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's "Needs your attention" routes, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private static ApiEndpointDoc[] DeviceAttentionEndpoints =>
    [
        new("GET", "/api/v1/me/attention", "What waits for your answer: the same entries as the website's page.",
            [],
            null,
            "{\n  \"count\": 1,\n  \"entries\": [\n    {\n      \"kind\": \"AccessRequest\",\n      \"group\": \"PeopleAsking\",\n"
                + "      \"id\": \"<guid>\",\n      \"title\": \"Sina W. wants to join Kellerwand\",\n      \"text\": null,\n"
                + "      \"detail\": \"account 5 months old\",\n      \"time\": \"<time>\",\n      \"path\": \"/walls/<guid>?view=settings\",\n"
                + "      \"wallId\": \"<guid>\",\n      \"gymId\": null,\n      \"grade\": null,\n"
                + "      \"answers\": [\"Approve\", \"Decline\", \"ApproveAsGuest\", \"DeclineAndBlock\"],\n      \"website\": null\n    }\n  ],\n  \"moreReports\": 0\n}",
            "Device key only. From contract 1.24.0. path is the website page that shows the entry. An empty answers means that page is needed."),
        new("GET", "/api/v1/me/attention/count", "Only how many entries wait, for a badge.",
            [],
            null,
            "{\n  \"count\": 1\n}",
            "Device key only. From contract 1.24.0. Cheaper than the list."),
    ];
}
