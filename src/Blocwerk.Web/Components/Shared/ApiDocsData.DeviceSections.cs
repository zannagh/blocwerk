// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>Changing a gym's sections and their boulders, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string SectionWriteNotes =
        "Device key only; counted in the key's write limit. A refusal is { message }: 400 with the reason, 403 without the role "
        + "(with code terms-not-accepted before you agreed to the community rules), 404 for what is not there, is another gym's or is not yours to read.";

    private const string SectionTagsJson =
        "{ \"styles\": [ \"Power\" ], \"holdTypes\": [], \"votedStyles\": [ { \"name\": \"Dynamic\", \"count\": 2 } ], "
        + "\"votedHoldTypes\": [ { \"name\": \"Crimp\", \"count\": 1 } ] }";

    private const string SectionBoulderJson =
        "{\n  \"id\": \"<guid>\", \"name\": \"Red\", \"grade\": \"6A\", \"holdColor\": \"red\", \"setOn\": \"2026-12-20\",\n"
        + "  \"rule\": null, \"isTakenDown\": false, \"myBest\": null, \"place\": { \"x\": 3.2, \"y\": 4.1 },\n"
        + "  \"tags\": " + SectionTagsJson + "\n}";

    private const string BroughtBackJson = "{\n  \"broughtBack\": 12,\n  \"left\": 0\n}";

    private static ApiParamDoc[] SectionParams => [GymParam, new("sectionId", "path", "A section of the gym.")];

    private static ApiEndpointDoc[] DeviceSectionEndpoints => [.. DeviceSectionManageEndpoints, .. DeviceSectionBoulderWriteEndpoints];

    private static ApiEndpointDoc[] DeviceSectionManageEndpoints =>
    [
        new("GET", "/api/v1/gyms/{gymId}/sections/closed", "The gym's closed sections, by name. The people who run it.", [GymParam], null,
            "[\n  { \"id\": \"<guid>\", \"name\": \"Cave\" }\n]",
            "Device key only. 403 for anybody else, 404 for a gym that does not exist or is hidden."),
        new("POST", "/api/v1/gyms/{gymId}/sections", "Add a section. The people who run the gym.", [GymParam],
            "{\n  \"name\": \"Cave\"\n}", "{\n  \"id\": \"<guid>\",\n  \"name\": \"Cave\"\n}",
            SectionWriteNotes + " name has at most 64 characters and no other open section of the gym has it."),
        new("PUT", "/api/v1/gyms/{gymId}/sections/{sectionId}", "Rename a section.", SectionParams,
            "{\n  \"name\": \"Big cave\"\n}", null, SectionWriteNotes + " 204."),
        new("POST", "/api/v1/gyms/{gymId}/sections/{sectionId}/close", "Close a section: nothing new is added, and only the gym's admins and moderators (and app administrators, by its id) still read it.", SectionParams,
            null, null, SectionWriteNotes + " 204."),
        new("POST", "/api/v1/gyms/{gymId}/sections/{sectionId}/open", "Open a closed section again.", SectionParams,
            null, null, SectionWriteNotes + " 204."),
        new("POST", "/api/v1/gyms/{gymId}/sections/{sectionId}/reset", "The section was set anew: archive every boulder there.", SectionParams,
            null, "{\n  \"archived\": 12\n}", SectionWriteNotes),
        new("POST", "/api/v1/gyms/{gymId}/sections/{sectionId}/undo-reset", "Undo a reset of the last 7 days.", SectionParams,
            "{\n  \"at\": \"2026-12-20T18:05:00.123456+00:00\"\n}", BroughtBackJson,
            SectionWriteNotes + " at is lastReset.at of the section, exactly as answered. left did not fit in the section."),
    ];

    private static ApiEndpointDoc[] DeviceSectionBoulderWriteEndpoints =>
    [
        new("GET", "/api/v1/gyms/{gymId}/sections/{sectionId}/boulders/similar", "Boulders that could be the one you are about to add.",
            [.. SectionParams, new("grade", "query", "The grade entered."), new("holdColor", "query", "The colour entered.")],
            null, "[ " + "{ … }" + " ]",
            "Device key only. The same colour and at most one grade away, in the shape of the section's list; empty for unknown values."),
        new("POST", "/api/v1/gyms/{gymId}/sections/{sectionId}/boulders", "Add a boulder to a section.", SectionParams,
            "{\n  \"clientRequestId\": \"<guid>\",\n  \"grade\": \"6A\",\n  \"holdColor\": \"red\",\n  \"setOn\": \"2026-12-20\",\n"
            + "  \"place\": { \"x\": 3.2, \"y\": 4.1 },\n  \"styles\": [ \"Power\" ],\n  \"holdTypes\": []\n}",
            SectionBoulderJson,
            SectionWriteNotes + " For who may add there (mayAdd). grade and holdColor are required; name, setOn and rule are optional, and so is place: a point inside the section on the gym's published map, else 400. "
            + "The same clientRequestId again answers the boulder already added; 409 while the first send is still running."),
        new("PUT", "/api/v1/gyms/{gymId}/boulders/{boulderId}", "Change a section's boulder.", SectionBoulderParams,
            "{\n  \"holdColor\": \"blue\",\n  \"name\": \"Dach\",\n  \"styles\": [ \"Power\" ]\n}", SectionBoulderJson,
            SectionWriteNotes + " The body is the whole boulder: name, setOn or rule left out is cleared, grade or place left out stays, and clearPlace: true takes the boulder off the map. "
            + "Another grade is for the people who run the gym."),
        new("POST", "/api/v1/gyms/{gymId}/boulders/{boulderId}/archive", "Mark a boulder as gone.", SectionBoulderParams,
            null, null, SectionWriteNotes + " 204."),
        new("POST", "/api/v1/gyms/{gymId}/boulders/{boulderId}/bring-back", "Bring a boulder back from the archive.", SectionBoulderParams,
            null, null, SectionWriteNotes + " 204."),
        new("POST", "/api/v1/gyms/{gymId}/boulders/{boulderId}/bring-back-all",
            "Bring back all that is gone because of whoever marked this one as gone. The people who run the gym.", SectionBoulderParams,
            null, BroughtBackJson, SectionWriteNotes + " goneBySamePerson on the boulder says how many it is about."),
        new("PUT", "/api/v1/gyms/{gymId}/boulders/{boulderId}/styles", "Say what a section's boulder is like.", SectionBoulderParams,
            "{\n  \"styles\": [ \"Dynamic\" ],\n  \"holdTypes\": [ \"Crimp\" ]\n}",
            "{\n  \"tags\": " + SectionTagsJson + ",\n  \"mine\": { \"styles\": [ \"Dynamic\" ], \"holdTypes\": [ \"Crimp\" ] }\n}",
            SectionWriteNotes + " Sets your whole vote, at most three; empty lists take it back, also where you no longer read the boulder "
            + "(200, and tags is null then). Voting is for whoever may take part there and has logged the boulder or added it (maySayStyles on the boulder). The section's list, the map and the boulder carry tags; "
            + "adding and changing a boulder take styles and holdTypes from the people who run the gym, left out they stay."),
        new("PUT", "/api/v1/gyms/{gymId}/boulders/{boulderId}/styles/hidden", "Set which styles and hold types climbers named the gym does not show.",
            SectionBoulderParams,
            "{\n  \"styles\": [ \"Power\" ],\n  \"holdTypes\": []\n}",
            "{\n  \"tags\": " + SectionTagsJson + ",\n  \"hidden\": { \"styles\": [ \"Power\" ], \"holdTypes\": [] }\n}",
            SectionWriteNotes + " The people who run the gym. Both lists are all that is hidden from now on, so send back what hiddenStyles on the boulder says "
            + "with one more or one less; empty lists show everything again."),
    ];
}
