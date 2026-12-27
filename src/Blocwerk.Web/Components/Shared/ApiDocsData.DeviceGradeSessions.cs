// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>Logging by grade without a gym, a session in no place and a session added afterwards, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string GradeNotes = "Device key only. " + GradeRules;

    private const string GradeLoggingNotes = "A device key, or a personal key you allowed to log climbs. " + GradeRules;

    private const string GradeRules =
        "Reads take the key's sync limit, writes its write limit. A refusal is { message }: 400 for a bad body, "
        + "403 for a suspended account, 404 for what is not there or not yours.";

    private const string GradeAscentJson =
        "{\n  \"id\": \"<guid>\", \"gymId\": null, \"withoutGym\": true, \"grade\": \"6B\", \"type\": \"Send\",\n"
        + "  \"loggedAt\": \"2026-12-20T18:05:00+00:00\", \"clientRequestId\": null, \"activityId\": \"<guid>\"\n}";

    private const string PlacedSessionJson =
        "{\n  \"id\": \"<guid>\", \"place\": \"none\", \"wallId\": null, \"gymId\": null,\n"
        + "  \"startedAt\": \"2026-12-20T18:00:00+00:00\", \"endedAt\": null, \"closesAt\": \"2026-12-20T22:00:00+00:00\"\n}";

    private static ApiEndpointDoc[] DeviceGradeSessionEndpoints =>
    [
        new("GET", "/api/v1/me/grade-ascents", "Your climbs logged by grade without a gym, newest first, in pages.",
            [new("page", "query", "Zero-based page, 0 to 19."), new("limit", "query", "Climbs a page, 1 to 50 (default 20).")],
            null,
            "{\n  \"ascents\": [ " + "{ … }" + " ],\n  \"nextPage\": null\n}",
            GradeLoggingNotes + " Never the climbs of a gym that was deleted since: those are at /api/v1/me/gym-ascents, with withoutGym false."),
        new("POST", "/api/v1/me/grade-ascents", "Log a climb by its grade, in no gym.", [],
            "{\n  \"grade\": \"6B\",\n  \"type\": \"Send\",\n  \"clientRequestId\": \"<guid>\"\n}",
            GradeAscentJson,
            GradeLoggingNotes + " As POST /api/v1/gyms/{gymId}/ascents, without the gym. Both take an optional sessionId: one of your ended "
            + "sessions in the same place (a session added afterwards). The climb is then logged at that session's start, or at a "
            + "loggedAt inside the session (400 outside it), and belongs to its activity; 404 for a session that is not yours, is "
            + "still live or is somewhere else. A clientRequestId used for a climb in a gym is a 400."),
        new("DELETE", "/api/v1/me/grade-ascents/{ascentId}", "Delete one of your climbs logged without a gym.",
            [new("ascentId", "path", "The climb.")], null, null,
            GradeLoggingNotes + " 204. 404 for a climb that is not yours or was logged in a gym."),
        new("POST", "/api/v1/me/sessions/grades", "Start a session in no place (no wall, no gym), ending any session that was still open.", [],
            "{\n  \"clientRequestId\": \"<guid>\"\n}",
            PlacedSessionJson,
            GradeNotes + " The body may be left out. It is your one live session, with wallId and gymId null. It closes by itself like "
            + "any session, by the climbs logged without a gym. Keep and end it with /api/v1/me/sessions/{id}/keep and /finish; "
            + "GET /api/v1/me/sessions/active never answers it."),
        new("POST", "/api/v1/me/sessions/past", "Add a session that is over, in a gym or in none.", [],
            "{\n  \"gymId\": null,\n  \"startedAt\": \"2026-12-14T18:00:00+01:00\",\n  \"minutes\": 90,\n  \"clientRequestId\": \"<guid>\"\n}",
            "{\n  \"session\": { … },\n  \"activity\": { … }\n}",
            GradeLoggingNotes + " startedAt needs its offset (Z or +01:00; 400 without one); minutes is 10 to 720; the end is at most five minutes "
            + "ahead of the server. The session is stored ended and enters the history as one you ended: its activity takes its start "
            + "and end. A live session stays open. Log its climbs with sessionId. The same clientRequestId again answers the session "
            + "already added; one used for another session is a 400. 404 for a gym that does not exist or is hidden."),
        new("POST", "/api/v1/me/sessions/past/open", "Add a session that is over and keep it open for logging, on a home wall, in a gym or in none.", [],
            "{\n  \"wallId\": \"<guid>\",\n  \"startedAt\": \"2026-12-19T10:00:00+01:00\",\n  \"minutes\": 90,\n  \"clientRequestId\": \"<guid>\"\n}",
            "{\n  \"session\": { …, \"loggingOpenedAt\": \"2026-12-21T19:00:00+00:00\" }\n}",
            GradeLoggingNotes + " As /past, without boulders, and wallId or gymId, not both. One at a time: 400 while a session runs or another "
            + "past session is open for logging. An own session of the same place and overlapping time is opened instead. Tick into it "
            + "with pastSessionId on POST /api/v1/me/attempts, or sessionId on the climbs by grade. While it is open no live session "
            + "starts; climbs without its id are still logged, at their own time."),
        new("GET", "/api/v1/me/sessions/logging", "Your past session open for logging.", [], null, "{\n  \"session\": { … }\n}",
            GradeLoggingNotes + " 404 when none is open."),
        new("POST", "/api/v1/me/sessions/{sessionId}/finish-logging", "Finish logging a past session.",
            [new("sessionId", "path", "The past session.")], null, "{\n  \"session\": { … }\n}",
            GradeLoggingNotes + " Safe to repeat. Climbs that name it are still taken afterwards, at its end. 404 for a session that is not "
            + "yours or is still live."),
        new("PUT", "/api/v1/me/sessions/{sessionId}/time", "Change the day, start or length of a session you added afterwards.",
            [new("sessionId", "path", "The past session.")],
            "{\n  \"startedAt\": \"2026-12-18T10:00:00+01:00\",\n  \"minutes\": 90\n}",
            "{\n  \"session\": { … },\n  \"from\": { \"startedAt\": \"2026-12-19T10:00:00+01:00\", \"minutes\": 120 },\n"
            + "  \"held\": 0, \"canUndo\": true, \"message\": \"Moved to Fri 18 Dec, 10:00 – 11:30.\"\n}",
            GradeLoggingNotes + " Its climbs move with it, each keeping its distance from the start; one after a shorter end is held "
            + "at the end (held). Undo is the same call with from, only when canUndo. 400 for a session recorded live, with Apple Health "
            + "times, one whose entry holds more than it, a time in the future or before 2000, an own session at the same place in "
            + "the new time, or a ticked boulder that did not hang on the new day. 403 for a tick in a gym section closed since. 409 when "
            + "it kept losing to another change."),
        new("GET", "/api/v1/sessions/active", "Your live session wherever it is: on a wall, in a gym or in no place.", [], null, PlacedSessionJson,
            GradeNotes + " place is wall, gym or none. 404 when no session is open."),
    ];
}
