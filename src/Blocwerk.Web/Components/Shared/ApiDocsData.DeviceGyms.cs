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
        + "  \"latitude\": null, \"longitude\": null, \"externalGymId\": null, \"isHidden\": false, \"isOwner\": true, \"myRole\": \"Admin\",\n  \"syncedFromTopLogger\": false, \"climbersAddBoulders\": false\n}";

    private const string GymAscentJson =
        "{\n  \"id\": \"<guid>\", \"gymId\": \"<guid>\", \"grade\": \"6B\", \"type\": \"Send\",\n"
        + "  \"loggedAt\": \"2026-12-20T18:05:00+00:00\", \"clientRequestId\": null, \"activityId\": \"<guid>\", \"withoutGym\": false\n}";

    private const string GymSessionJson =
        "{\n  \"id\": \"<guid>\", \"wallId\": null, \"gymId\": \"<guid>\", \"gymName\": \"Blockhaus\",\n"
        + "  \"startedAt\": \"2026-12-20T18:00:00+00:00\", \"endedAt\": null, \"closesAt\": \"2026-12-20T22:00:00+00:00\"\n}";

    private static ApiParamDoc GymParam => new("gymId", "path", "A gym.");

    private static ApiParamDoc[] SectionBoulderParams => [GymParam, new("boulderId", "path", "A boulder of one of the gym's sections.")];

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
        new("GET", "/api/v1/gyms/climbed-in", "The gyms you climb in, the latest climbed first.",
            [new("limit", "query", "How many gyms, 1 to 50 (default 5).")],
            null,
            "{\n  \"gyms\": [ " + "{ … }" + " ]\n}",
            LoggingNotes + " By your own climbs only: logged by grade, on a boulder of the gym's sections or walls, or imported from TopLogger. "
            + "Hidden gyms are left out. An empty list without any."),
        new("GET", "/api/v1/gyms/mine", "The gyms you help run, by name.", [], null,
            "{\n  \"gyms\": [ " + "{ … }" + " ]\n}",
            GymNotes + " Those where you are an admin or a moderator, hidden ones too. An empty list without any."),
        new("GET", "/api/v1/gyms/{gymId}", "One gym.", [GymParam], null, GymJson,
            LoggingNotes + " myRole is Admin, Moderator or null. A hidden gym is read by the people who run it and app admins only."),
        new("POST", "/api/v1/gyms", "Add a gym; you become its owner and an admin. Any account up to a few gyms (3 by default), app admins without a limit.",
            [],
            "{\n  \"name\": \"Blockhaus\",\n  \"address\": \"Musterstr. 1, Freiburg\",\n  \"latitude\": 47.99,\n  \"longitude\": 7.85\n}",
            GymJson,
            GymNotes + " 201. name (at most 256 characters) and address (at most 512) are required; latitude and longitude only together; "
            + "kind is Gym (Crag is refused for now); externalGymId links a TopLogger gym. The word filter applies. "
            + "403 at the limit (suggest the gym instead), and with code terms_not_accepted before you agreed to the community rules. "
            + "409 when a gym of this name is listed in this town; send addAnyway: true to add it all the same."),
        new("PUT", "/api/v1/gyms/{gymId}", "Change a gym. Its admins only.", [GymParam],
            "{\n  \"name\": \"Blockhaus Freiburg\",\n  \"address\": \"Musterstr. 1, Freiburg\"\n}",
            GymJson,
            GymNotes + " The body is the whole gym, as for POST: a field left out is cleared."),
        new("PUT", "/api/v1/gyms/{gymId}/climbers-add-boulders", "Let climbers add boulders to the sections and mark any as gone. Its admins only.",
            [GymParam], "{\n  \"allowed\": true\n}", null,
            GymNotes + " 204. Off until an admin of the gym turns it on; climbersAddBoulders on the gym says which. An app admin without a role there is refused too."),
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
        new("GET", "/api/v1/gyms/{gymId}/map", "The gym's published map and the boulders standing in its open sections.", [GymParam], null,
            "{\n  \"map\": { \"floors\": [ { \"id\": \"<guid>\", \"name\": \"Ground floor\", \"width\": 26, \"height\": 34, \"outline\": [], "
            + "\"walls\": [], \"sections\": [], \"labels\": [] } ] },\n  \"boulders\": [\n    { \"id\": \"<guid>\", \"sectionId\": \"<guid>\", "
            + "\"name\": \"Red\", \"grade\": \"6A\", \"holdColor\": \"red\", \"setOn\": \"2026-12-20\", \"place\": { \"x\": 3.2, \"y\": 4.1 }, \"myBest\": \"Send\",\n"
            + "      \"tags\": " + SectionTagsJson + " }\n  ]\n}",
            GymNotes + " map is null when the gym has published none, and boulders is empty then. place may lie outside its section after the map was drawn anew: draw no dot then."),
        new("GET", "/api/v1/gyms/{gymId}/sections/{sectionId}/boulders", "A section and its boulders, the latest set first.",
            [GymParam, new("sectionId", "path", "A section of the gym."), new("archived", "query", "true for the boulders that stood there before (default false).")],
            null,
            "{\n  \"id\": \"<guid>\", \"name\": \"Cave\", \"isClosed\": false, \"hasArchive\": true,\n  \"boulders\": [\n"
            + "    { \"id\": \"<guid>\", \"name\": \"Red\", \"grade\": \"6A\", \"holdColor\": \"red\", \"setOn\": \"2026-12-20\",\n"
            + "      \"rule\": null, \"isTakenDown\": false, \"myBest\": \"Send\",\n"
            + "      \"tags\": " + SectionTagsJson + " }\n  ],\n"
            + "  \"mayAdd\": true, \"mayManage\": true, \"lastReset\": { \"at\": \"2026-12-20T18:05:00.123456+00:00\", \"boulders\": 12 }\n}",
            GymNotes + " grade, holdColor, setOn and rule can be null. myBest is your own best result, Attempt, Send or Flash, or null; nobody else is named. "
            + "holdColor is a colour of the holds, or several. A closed section is not in the list and answers here only the gym's admins and moderators and app administrators. 404 for a section of another gym. "
            + "mayAdd, mayManage and lastReset say what to offer; a server without them has none of the write routes."),
        new("GET", "/api/v1/gyms/{gymId}/sections/{sectionId}/grade-disputes", "Which grades of the section's boulders are disputed, for a mark in lists.",
            [GymParam, new("sectionId", "path", "A section of the gym.")],
            null,
            "{\n  \"disputes\": [ { \"boulderId\": \"<guid>\", \"lap\": 1, \"grade\": \"6C\" } ]\n}",
            GymNotes + " For a gym's section; a wall's boulders are answered by /api/v1/walls/{wallId}/grade-disputes. Same readers and 404s as the section's "
            + "boulders. grade is what an ascent counts as now, null while that is still the set grade."),
        new("GET", "/api/v1/gyms/{gymId}/boulders/{boulderId}", "A section's boulder as its web page shows it to you.", SectionBoulderParams, null,
            "{\n  \"id\": \"<guid>\", \"gymId\": \"<guid>\", \"gymName\": \"Blockhaus\", \"sectionId\": \"<guid>\", \"sectionName\": \"Cave\",\n"
            + "  \"isSectionClosed\": false, \"name\": \"Red\", \"grade\": \"6A\", \"holdColor\": \"red\", \"setOn\": \"2026-12-20\", \"rule\": null,\n"
            + "  \"isArchived\": false, \"isTakenDown\": false, \"addedBy\": null, \"addedByMe\": false, \"mayTakePart\": true, \"mayModerate\": false,\n"
            + "  \"shownAs\": \"MadeUp\", \"rating\": { \"average\": 3.5, \"count\": 2, \"mine\": 4 },\n"
            + "  \"logs\": [ { \"id\": \"<guid>\", \"type\": \"Send\", \"timestamp\": \"2026-12-20T18:05:00+00:00\", \"timeIsWallClock\": false, \"laps\": null } ],\n"
            + "  \"mayEdit\": false, \"mayGrade\": false, \"mayArchive\": true, \"mayBringBack\": false, \"goneBySamePerson\": 0,\n"
            + "  \"tags\": " + SectionTagsJson + ",\n  \"myStyles\": { \"styles\": [ \"Dynamic\" ], \"holdTypes\": [] }, \"maySayStyles\": true, \"hiddenStyles\": null\n}",
            GymNotes + " logs are your own only. Log, rate, comment and report on the routes a wall's boulder uses. A taken down boulder is "
            + "answered to the gym's people and to whoever added it."),
        new("GET", "/api/v1/gyms/{gymId}/boulders/{boulderId}/comments", "The boulder's comments, newest first.",
            [.. SectionBoulderParams, new("limit", "query", "How many of the newest, 1 to 500 (default 10).")],
            null,
            "{\n  \"comments\": [ { \"id\": \"<guid>\", \"boulderId\": \"<guid>\", \"author\": { \"id\": null, \"name\": \"Sam\", \"hasAvatar\": false },\n"
            + "      \"text\": \"Nice one\", \"createdAt\": \"2026-12-20T18:05:00+00:00\" } ],\n  \"total\": 1\n}",
            GymNotes + " author.id is set on your own only. Who does not share their info in gyms stands under a made-up name, which may differ from one read to the next."),
        new("GET", "/api/v1/gyms/{gymId}/boulders/{boulderId}/beta-videos", "The boulder's beta videos you are shown.", SectionBoulderParams, null,
            "[\n  { … as for a wall's boulder … }\n]",
            GymNotes + " As a wall's list; note says why others do not see your own clip, when they do not. Play them on /api/v1/beta-videos/{id}."),
        new("POST", "/api/v1/gyms/{gymId}/boulders/{boulderId}/beta-videos", "Add a beta video, multipart as for a wall's boulder.",
            [.. SectionBoulderParams, new("clientRequestId", "query", "Optional replay key.")], null,
            "{\n  \"applied\": true, \"clientRequestId\": null, \"result\": { \"videoId\": \"<guid>\" }\n}",
            GymNotes + " 403 when you can't add anything here now, 403 with code terms-not-accepted before you agreed to the community rules, "
            + "409 past the day's limit or the quota."),
        new("DELETE", "/api/v1/gyms/{gymId}/boulders/{boulderId}/beta-videos/{videoId}", "Delete your own beta video, or any as one of the gym's people.",
            [.. SectionBoulderParams, new("videoId", "path", "The clip.")], null,
            "{\n  \"applied\": true, \"clientRequestId\": null, \"result\": { \"videoId\": \"<guid>\" }\n}",
            GymNotes + " 404 for a clip you are not shown or may not delete."),
        new("GET", "/api/v1/gyms/{gymId}/boulders/{boulderId}/grade-vote", "The grade votes, as for a wall's boulder.", SectionBoulderParams, null, "{\n  \"laps\": [ { … } ]\n}",
            GymNotes + " Body and answers as for a wall's boulder."),
        new("PUT", "/api/v1/gyms/{gymId}/boulders/{boulderId}/grade-vote", "Set your vote.", SectionBoulderParams,
            "{\n  \"grade\": \"6B\",\n  \"setGradeSeen\": \"6A\"\n}", "{\n  \"laps\": [ { … } ]\n}",
            GymNotes + " 403 without a log of the boulder, for its setter, and when you can't take part there."),
        new("DELETE", "/api/v1/gyms/{gymId}/boulders/{boulderId}/grade-vote", "Take your vote back.",
            [.. SectionBoulderParams, new("lap", "query", "The number of laps (default 1).")], null, "{\n  \"laps\": [ { … } ]\n}", GymNotes),
        new("POST", "/api/v1/gyms/{gymId}/boulders/{boulderId}/grade-vote/decide", "Keep or move the set grade. The gym's people.", SectionBoulderParams,
            "{\n  \"action\": \"move\",\n  \"grade\": \"6B\",\n  \"setGradeSeen\": \"6A\",\n  \"votesSeen\": [ { \"grade\": \"6B\", \"count\": 1 } ]\n}",
            "{\n  \"laps\": [ { … } ]\n}", GymNotes + " 409 when the grade or the votes changed meanwhile."),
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
        new("PUT", "/api/v1/me/gym-ascents/{ascentId}/time", "Move one of your climbs to another day or time, whichever gym.",
            [new("ascentId", "path", "The climb.")],
            "{\n  \"at\": \"2026-12-19T18:30:00\",\n  \"timeIsWallClock\": true\n}",
            "{\n  \"logId\": \"<guid>\",\n  \"from\": \"2026-12-21T17:05:12.345+00:00\",\n  \"fromIsWallClock\": false,\n  \"to\": \"2026-12-19T18:30:00+00:00\",\n  \"toIsWallClock\": true,\n  \"activityId\": \"<guid>\",\n  \"sessionId\": null,\n  \"oldRemoved\": true,\n  \"message\": \"Moved to Sat 19 Dec at Blockhaus. The entry of Mon 21 Dec was left empty and is removed; Undo does not bring it back.\"\n}",
            LoggingNotes + " " + "Moves your own climb to another day or time. at is an instant, or with timeIsWallClock a picked clock time in your profile's zone (its offset is ignored). It joins your ended session at that place whose window holds the time, else the day's climbing nearby, else a new entry; no session is made up. The entry it left goes when nothing is left in it and you put nothing in by hand (length, Health, effort, rating, a session added afterwards). Undo: the same call with from and fromIsWallClock. 400 for a time in the future or before 2000, or a day the boulder did not hang; 404 for a climb that is not yours; 409 when it kept changing meanwhile (try again)."),
        new("POST", "/api/v1/gyms/{gymId}/sessions/{sessionId}/finish", "End this session of yours in the gym.",
            [GymParam, new("sessionId", "path", "The session.")], null,
            "{\n  \"session\": { … },\n  \"autoClosed\": false,\n  \"activity\": { … }\n}",
            GymNotes + " Answers as POST /api/v1/me/sessions/{id}/finish does for a wall session; a repeat answers the same again."),
    ];

    private static ApiEndpointDoc[] DeviceGymClaimEndpoints =>
    [
        new("GET", "/api/v1/gyms/claims", "Your own claims on a gym (requests to maintain it), newest first.", [], null,
            "{\n  \"claims\": [ " + "{ … }" + " ]\n}",
            GymNotes + " status is Pending, Approved, Declined or Withdrawn; answer says why one was declined."),
        new("POST", "/api/v1/gyms/{gymId}/claims", "Claim a gym: ask to maintain it. An app admin decides.",
            [new("gymId", "path", "The gym.")],
            "{\n  \"relation\": \"Staff\",\n  \"reason\": \"I have set the routes there since March.\"\n}",
            "{\n  \"id\": \"<guid>\", \"gymId\": \"<guid>\", \"gymName\": \"Blockhaus\", \"relation\": \"Staff\",\n"
            + "  \"reason\": \"I have set the routes there since March.\", \"status\": \"Pending\",\n"
            + "  \"createdAt\": \"2026-12-28T18:05:00+00:00\", \"answer\": null\n}",
            GymNotes + " 201. relation is Climber, Staff or Operator. The word filter applies. 400 for a gym you maintain already, a claim on it that waits, "
            + "and past 3 claims a day; 403 with code terms_not_accepted before you agreed to the community rules."),
        new("DELETE", "/api/v1/gyms/claims/{claimId}", "Take a waiting claim back.",
            [new("claimId", "path", "Your claim.")], null, null,
            GymNotes + " 204. 400 for one that is not yours or no longer waits."),
    ];

    private static ApiEndpointDoc[] DeviceGymRequestEndpoints =>
    [
        new("GET", "/api/v1/gyms/requests", "Your own suggestions of a gym, newest first.", [], null,
            "{\n  \"requests\": [ " + "{ … }" + " ]\n}",
            GymNotes + " status is Pending, Approved, Declined or Withdrawn; answer says why one was declined; gymId is the gym an approval created."),
        new("POST", "/api/v1/gyms/requests", "Suggest a gym; an app admin decides.",
            [],
            "{\n  \"name\": \"Blockhaus\",\n  \"address\": \"Freiburg\",\n  \"website\": null,\n  \"relation\": \"Climber\",\n  \"reason\": \"I climb there.\"\n}",
            "{\n  \"id\": \"<guid>\", \"name\": \"Blockhaus\", \"address\": \"Freiburg\", \"website\": null,\n"
            + "  \"relation\": \"Climber\", \"reason\": \"I climb there.\", \"status\": \"Pending\",\n"
            + "  \"createdAt\": \"2026-12-20T18:05:00+00:00\", \"answer\": null, \"gymId\": null\n}",
            GymNotes + " 201. relation is Climber, Staff or Operator; website is optional (http or https). The word filter applies. "
            + "400 past 3 suggestions a day, and 403 with code terms_not_accepted before you agreed to the community rules."),
        new("DELETE", "/api/v1/gyms/requests/{requestId}", "Take a waiting suggestion back.",
            [new("requestId", "path", "Your suggestion.")], null, null,
            GymNotes + " 204. 400 for one that is not yours or no longer waits."),
    ];
}
