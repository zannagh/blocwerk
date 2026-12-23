// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>Public gyms (list, duplicate check, add, change, maintainers, walls, sections), for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string GymRules =
        "Reads take the key's sync limit, writes its write limit. A refusal is { message }: 400 for a bad body, "
        + "403 without the role, 404 for a gym that does not exist or is hidden.";

    private const string GymNotes = "Device key only. " + GymRules;

    private const string LoggingNotes = "A device key, or a personal key you allowed to log climbs. " + GymRules;

    private const string GymJson =
        "{\n  \"id\": \"<guid>\", \"name\": \"Blockhaus\", \"kind\": \"Gym\", \"address\": \"Musterstr. 1, Freiburg\",\n"
        + "  \"latitude\": null, \"longitude\": null, \"externalGymId\": null, \"isHidden\": false, \"isOwner\": true, \"myRole\": \"Admin\",\n  \"syncedFromTopLogger\": false\n}";

    private const string GymAscentJson =
        "{\n  \"id\": \"<guid>\", \"gymId\": \"<guid>\", \"grade\": \"6B\", \"type\": \"Send\",\n"
        + "  \"loggedAt\": \"2026-12-20T18:05:00+00:00\", \"clientRequestId\": null, \"activityId\": \"<guid>\", \"withoutGym\": false\n}";

    private const string GymSessionJson =
        "{\n  \"id\": \"<guid>\", \"wallId\": null, \"gymId\": \"<guid>\", \"gymName\": \"Blockhaus\",\n"
        + "  \"startedAt\": \"2026-12-20T18:00:00+00:00\", \"endedAt\": null, \"closesAt\": \"2026-12-20T22:00:00+00:00\"\n}";

    private static ApiParamDoc GymParam => new("gymId", "path", "A gym.");

    private static ApiEndpointDoc[] DeviceGymEndpoints =>
    [
        new("GET", "/api/v1/gyms", "The gyms, by name, in pages.",
            [new("page", "query", "Zero-based page, 0 to 19."), new("limit", "query", "Gyms a page, 1 to 50 (default 20).")],
            null,
            "{\n  \"gyms\": [ " + "{ … }" + " ],\n  \"nextPage\": 1\n}",
            LoggingNotes + " nextPage is null on the last page. Hidden gyms are never listed."),
        new("GET", "/api/v1/gyms/search", "The duplicate check before adding a gym: gyms with a similar name in the same town.",
            [new("name", "query", "Part of the name, two characters or more."), new("town", "query", "Optional: part of the address.")],
            null,
            "[ " + "{ … }" + " ]",
            LoggingNotes + " At most 50, by name; case is ignored. A shorter name answers an empty list."),
        new("GET", "/api/v1/gyms/{gymId}", "One gym.", [GymParam], null, GymJson,
            LoggingNotes + " myRole is Admin, Moderator or null. A hidden gym is read by the people who run it and app admins only."),
        new("POST", "/api/v1/gyms", "Add a gym. App admins only; you become its owner and an admin.",
            [],
            "{\n  \"name\": \"Blockhaus\",\n  \"address\": \"Musterstr. 1, Freiburg\",\n  \"latitude\": 47.99,\n  \"longitude\": 7.85\n}",
            GymJson,
            GymNotes + " 201. name (at most 256 characters) and address (at most 512) are required; latitude and longitude only together; "
            + "kind is Gym (Crag is refused for now); externalGymId links a TopLogger gym. The word filter applies. "
            + "403 for anybody but an app admin, and with code terms_not_accepted before you agreed to the community rules."),
        new("PUT", "/api/v1/gyms/{gymId}", "Change a gym. Its admins only.", [GymParam],
            "{\n  \"name\": \"Blockhaus Freiburg\",\n  \"address\": \"Musterstr. 1, Freiburg\"\n}",
            GymJson,
            GymNotes + " The body is the whole gym, as for POST: a field left out is cleared."),
        new("GET", "/api/v1/gyms/{gymId}/members", "The gym's admins and moderators.", [GymParam], null,
            "[\n  { \"userId\": \"<guid>\", \"name\": \"Sam\", \"role\": \"Admin\", \"isOwner\": true }\n]",
            GymNotes + " For the gym's admins and moderators only. A role in a gym is the same role on each of its walls."),
        new("PUT", "/api/v1/gyms/{gymId}/members/{userId}", "Change the role of somebody who helps run the gym already. Admins only.",
            [GymParam, new("userId", "path", "The person.")],
            "{\n  \"role\": \"Moderator\"\n}",
            null,
            GymNotes + " 204. The owner's role cannot be changed (400). Nobody new is added here (404): an admin invites them on the gym's page."),
        new("DELETE", "/api/v1/gyms/{gymId}/members/{userId}", "Take a person's role away. Admins, or the person themselves.",
            [GymParam, new("userId", "path", "The person.")],
            null,
            null,
            GymNotes + " 204. The owner cannot be removed (400)."),
        new("GET", "/api/v1/gyms/{gymId}/walls", "The gym's walls you may read.", [GymParam], null,
            "[\n  { \"id\": \"<guid>\", \"name\": \"Spray wall\", \"photoSha256\": \"<hex>\" }\n]",
            GymNotes + " Every wall for the people who run the gym; for anybody else the walls they are a member of and, while the server has "
            + "public walls switched on, the others that are not being updated. A gym's wall is public whatever its own setting says."),
        new("GET", "/api/v1/gyms/{gymId}/sections", "The gym's open sections, by name.", [GymParam], null,
            "[\n  { \"id\": \"<guid>\", \"name\": \"Cave\", \"boulderCount\": 12, \"lastSet\": \"2026-12-20\", \"holdColors\": [\"red\", \"blue\"] }\n]",
            GymNotes + " An empty list when it has none. lastSet is the latest day a boulder there was set, or null. A hidden gym's sections are read by the people who run it only."),
        new("GET", "/api/v1/gyms/{gymId}/sections/{sectionId}/boulders", "A section and its boulders, the latest set first.",
            [GymParam, new("sectionId", "path", "A section of the gym."), new("archived", "query", "true for the boulders that stood there before (default false).")],
            null,
            "{\n  \"id\": \"<guid>\", \"name\": \"Cave\", \"isClosed\": false, \"hasArchive\": true,\n  \"boulders\": [\n"
            + "    { \"id\": \"<guid>\", \"name\": \"Red\", \"grade\": \"6A\", \"holdColor\": \"red\", \"setOn\": \"2026-12-20\",\n"
            + "      \"rule\": null, \"isTakenDown\": false, \"myBest\": \"Send\" }\n  ]\n}",
            GymNotes + " grade, holdColor, setOn and rule can be null. myBest is your own best result, Attempt, Send or Flash, or null; nobody else is named. "
            + "holdColor is a colour of the holds, or several. A closed section is not in the list but still answers here. 404 for a section of another gym."),
        new("GET", "/api/v1/gyms/{gymId}/ascents", "Your own climbs logged by grade in the gym, newest first, in pages.",
            [GymParam, new("page", "query", "Zero-based page, 0 to 19."), new("limit", "query", "Climbs a page, 1 to 50 (default 20).")],
            null,
            "{\n  \"ascents\": [ " + "{ … }" + " ],\n  \"nextPage\": null\n}",
            LoggingNotes + " Yours only: nobody else reads them. Also answered while the gym is hidden."),
        new("POST", "/api/v1/gyms/{gymId}/ascents", "Log a climb by its grade.", [GymParam],
            "{\n  \"grade\": \"6B\",\n  \"type\": \"Send\",\n  \"clientRequestId\": \"<guid>\"\n}",
            GymAscentJson,
            LoggingNotes + " grade is a Font or V grade (6B, V5) and is stored and answered as Font; type is Attempt, Send or Flash; loggedAt is optional "
            + "(now) and at most five minutes ahead of the server. The same clientRequestId again answers the climb already saved; the empty id, or one used in another gym, is a 400. "
            + "Sends and flashes count in your rating and every climb in your activities. When the gym's syncedFromTopLogger is true, "
            + "what you log here may count twice."),
        new("DELETE", "/api/v1/gyms/{gymId}/ascents/{ascentId}", "Delete one of your climbs in the gym.",
            [GymParam, new("ascentId", "path", "The climb.")], null, null,
            LoggingNotes + " 204. 404 for a climb that is not yours or not in this gym."),
        new("POST", "/api/v1/gyms/{gymId}/sessions", "Start a session in the gym, ending any session that was still open.", [GymParam],
            "{\n  \"clientRequestId\": \"<guid>\"\n}",
            GymSessionJson,
            GymNotes + " The body may be left out. It is your one live session, with gymId and gymName in place of wallId and "
            + "wallName. The /api/v1/me/sessions routes always name a wall and never answer it: read it at "
            + "GET /api/v1/gyms/sessions/active. It closes by itself like a wall session, by what is logged in the gym."),
        new("GET", "/api/v1/gyms/sessions/active", "Your live session, when it is in a gym.", [], null, GymSessionJson,
            GymNotes + " 404 when no session is open or the open one is on a wall or in no place."),
        new("POST", "/api/v1/gyms/{gymId}/sessions/{sessionId}/keep", "\"Still climbing\": inactivity of this gym session counts from now.",
            [GymParam, new("sessionId", "path", "The session.")], null, GymSessionJson,
            GymNotes + " 409 once the session has ended."),
        new("GET", "/api/v1/me/gym-ascents", "All your climbs logged by grade, whichever gym, newest first, in pages.",
            [new("page", "query", "Zero-based page, 0 to 19."), new("limit", "query", "Climbs a page, 1 to 50 (default 20).")],
            null,
            "{\n  \"ascents\": [ " + "{ … }" + " ],\n  \"nextPage\": null\n}",
            LoggingNotes + " Also the climbs of a gym that was deleted since (gymId null, withoutGym false) and those logged without a gym (withoutGym true)."),
        new("DELETE", "/api/v1/me/gym-ascents/{ascentId}", "Delete one of your climbs, whichever gym.",
            [new("ascentId", "path", "The climb.")], null, null,
            LoggingNotes + " 204. 404 for a climb that is not yours."),
        new("POST", "/api/v1/gyms/{gymId}/sessions/{sessionId}/finish", "End this session of yours in the gym.",
            [GymParam, new("sessionId", "path", "The session.")], null,
            "{\n  \"session\": { … },\n  \"autoClosed\": false,\n  \"activity\": { … }\n}",
            GymNotes + " Answers as POST /api/v1/me/sessions/{id}/finish does for a wall session; a repeat answers the same again."),
    ];
}
